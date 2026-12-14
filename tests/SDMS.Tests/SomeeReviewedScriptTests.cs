using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using SDMS.Data;
using SDMS.Models;
using Xunit;
using Xunit.Abstractions;

namespace SDMS.Tests;

public class SomeeReviewedScriptTests(ITestOutputHelper output)
{
    [LocalSqlServerFact]
    public async Task Sqlcmd_rejects_wrong_target_and_drift_rolls_back_failed_phase_resumes_and_preserves_history()
    {
        var options = await SomeeMigrationReviewTests.NewDatabaseAsync();
        await using var db = new ApplicationDbContext(options);
        await db.GetService<IMigrator>().MigrateAsync("20261203092534_AddTransferStageDiscrepancies");
        var target = db.Database.GetDbConnection().Database;
        Assert.StartsWith("SDMS_MigrationReview_Test_", target);
        output.WriteLine("Isolated database retained: " + target);
        db.Users.Add(new ApplicationUser { Id = "FIXTURE_U", FullName = "Migration fixture" });
        db.NhanViens.Add(new NhanVien { MaNhanVien = "FIXTURE_E", UserId = "FIXTURE_U", ChucVu = "WarehouseShipper", HoTen = "Fixture" });
        db.KhachHangs.Add(new KhachHang { MaKhachHang = "FIXTURE_C", HoTen = "Fixture", SoDienThoai = "0900000000" });
        db.KhoHangs.Add(new KhoHang { MaKhoHang = "FIXTURE_K", TenKho = "Fixture" });
        var role = await db.Roles.SingleAsync(r => r.NormalizedName == "WAREHOUSESHIPPER");
        db.UserRoles.Add(new Microsoft.AspNetCore.Identity.IdentityUserRole<string> { UserId = "FIXTURE_U", RoleId = role.Id });
        db.RoleClaims.Add(new Microsoft.AspNetCore.Identity.IdentityRoleClaim<string> { RoleId = role.Id, ClaimType = "fixture_permission", ClaimValue = "legacy_warehouse" });
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync("""
            INSERT DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,TongKhoiLuong,PhiGiaoHang,SoTienCOD,TrangThaiDonHang,ThoiGianTao)
            VALUES (N'FIXTURE_O',N'FIXTURE_C',N'Fixture',N'0900000001',1,12345,100,N'Giao hàng thành công',GETDATE());
            INSERT DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,TongKhoiLuong,PhiGiaoHang,SoTienCOD,TrangThaiDonHang,ThoiGianTao)
            VALUES (N'FIXTURE_W',N'FIXTURE_C',N'Fixture',N'0900000001',1,12345,0,N'Đã phân công',GETDATE());
            INSERT HanhTrinhDonHang (MaHanhTrinh,MaDonHang,MaNhanVien,ThoiGianTiepNhan,TrangThai)
            VALUES (N'FIXTURE_H1',N'FIXTURE_O',N'FIXTURE_E','2026-01-01',N'Giao hàng thất bại'),
                   (N'FIXTURE_H2',N'FIXTURE_O',N'FIXTURE_E','2026-01-01',N'Thành công');
            INSERT HanhTrinhDonHang (MaHanhTrinh,MaDonHang,MaNhanVien,ThoiGianTiepNhan,TrangThai)
            VALUES (N'FIXTURE_HW',N'FIXTURE_W',N'FIXTURE_E','2026-01-01',N'Chờ shipper lấy hàng');
            INSERT TonKho (MaKhoHang,MaDonHang,SoLuongKienHang,KhoiLuongThucTe,TrangThai,ThoiGianCapNhat)
            VALUES (N'FIXTURE_K',N'FIXTURE_W',3,1,N'Trong kho',GETDATE());
            INSERT ThanhToan (MaThanhToan,MaDonHang,MaShipper,SoTienThanhToan,PhuongThucThanhToan,ThoiGianThanhToan,TrangThaiThanhToan)
            VALUES (N'FIXTURE_P',N'FIXTURE_O',N'FIXTURE_E',100,N'COD',GETDATE(),N'Đã nộp COD');
            """);
        await db.Database.OpenConnectionAsync();
        var sqlConnection = (SqlConnection)db.Database.GetDbConnection();
        await using var serverCommand = sqlConnection.CreateCommand();
        serverCommand.CommandText = "SELECT CONVERT(nvarchar(128),SERVERPROPERTY('ServerName'))";
        var server = (string)(await serverCommand.ExecuteScalarAsync())!;
        var directory = Path.Combine(SomeeMigrationReviewTests.Root, "docs", "verification");
        var reviewed = Path.Combine(directory, "somee-22-to-26.reviewed.sql");

        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE ThanhToan DROP COLUMN ThoiGianNop,ThoiGianDoiSoat");
            await using var probe = sqlConnection.CreateCommand();
            probe.Transaction = (SqlTransaction)transaction.GetDbTransaction();
            probe.CommandText = await File.ReadAllTextAsync(Path.Combine(directory,"somee-preflight.reviewed.readonly.sql"));
            long missing = 0;
            await using (var rows = await probe.ExecuteReaderAsync())
            {
                do
                {
                    while(await rows.ReadAsync())
                    {
                        if(rows.GetName(0)!="Finding") continue;
                        if(rows.FieldCount==2 && rows.GetString(0)=="MissingAppliedSchemaColumn") missing=rows.GetInt64(1);
                        if(rows.FieldCount>2 && rows.GetString(0)=="LegacyCodNeedsEvidence")
                        {
                            Assert.True(rows.IsDBNull(rows.GetOrdinal("ThoiGianNop")));
                            Assert.True(rows.IsDBNull(rows.GetOrdinal("ThoiGianDoiSoat")));
                        }
                    }
                } while(await rows.NextResultAsync());
            }
            Assert.Equal(2,missing);
            await transaction.RollbackAsync();
        }

        // Run every readonly result set on the isolated migration-22 fixture.
        await using (var command = sqlConnection.CreateCommand())
        {
            command.CommandText = "SET QUOTED_IDENTIFIER OFF;\n" + await File.ReadAllTextAsync(Path.Combine(directory, "somee-preflight.reviewed.readonly.sql"));
            await using var reader = await command.ExecuteReaderAsync();
            var summaries = 0;
            do
            {
                if (reader.FieldCount == 2 && reader.GetName(1) == "Affected") summaries++;
                while (await reader.ReadAsync()) { }
            } while (await reader.NextResultAsync());
            Assert.True(summaries >= 20);
        }
        async Task<int> Count() => (await db.Database.GetAppliedMigrationsAsync()).Count();
        var wrong = await SqlcmdAsync(reviewed, server, target, 22, expectedDatabase: target + "_WRONG");
        Assert.NotEqual(0, wrong.ExitCode); Assert.Contains("Wrong server or database", wrong.Text); Assert.Equal(22, await Count());
        var wrongPrefix = await SqlcmdAsync(reviewed, server, target, 23);
        Assert.NotEqual(0, wrongPrefix.ExitCode); Assert.Contains("exact expected prefix", wrongPrefix.Text); Assert.Equal(22, await Count());
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE DonHang ALTER COLUMN PhiGiaoHang decimal(17,2) NOT NULL");
        var drift = await SqlcmdAsync(reviewed, server, target, 22);
        Assert.NotEqual(0, drift.ExitCode); Assert.Contains("Schema does not match", drift.Text); Assert.Equal(22, await Count());
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE DonHang ALTER COLUMN PhiGiaoHang decimal(18,2) NOT NULL");

        await using (var filterCommand = sqlConnection.CreateCommand())
        {
            filterCommand.CommandText = "SELECT filter_definition FROM sys.indexes WHERE object_id=OBJECT_ID('HanhTrinhDonHang') AND name='IX_HanhTrinhDonHang_MaDonHang'";
            var filter = (string)(await filterCommand.ExecuteScalarAsync())!;
            Assert.Contains("Đang giao", filter);
            const string recreate = "DROP INDEX IX_HanhTrinhDonHang_MaDonHang ON HanhTrinhDonHang; CREATE UNIQUE INDEX IX_HanhTrinhDonHang_MaDonHang ON HanhTrinhDonHang(MaDonHang) WHERE ";
            // Only engine-owned catalog text from this isolated fixture is used in DDL.
            filterCommand.CommandText = recreate + filter.Replace("Đang giao", "Đanggiao");
            await filterCommand.ExecuteNonQueryAsync();
            var predicateDrift = await SqlcmdAsync(reviewed, server, target, 22);
            Assert.NotEqual(0, predicateDrift.ExitCode); Assert.Contains("Schema does not match", predicateDrift.Text); Assert.Equal(22, await Count());
            filterCommand.CommandText = recreate + filter;
            await filterCommand.ExecuteNonQueryAsync();
        }

        var text = (await File.ReadAllTextAsync(reviewed)).Replace("\r\n", "\n");
        var marker = "EXEC(N'ALTER TABLE [PhanCongCa] ADD [ChoPhepNhanDen] datetime2 NULL;');";
        Assert.Contains(marker, text);
        var injected = Path.Combine(SomeeMigrationReviewTests.Root, "obj", "SomeeReview", target + ".failure.sql");
        await File.WriteAllTextAsync(injected, text.Replace(marker, marker + "\nTHROW 51011,N'Injected fixture failure',1;\n"));
        var failure = await SqlcmdAsync(injected, server, target, 22);
        Assert.NotEqual(0, failure.ExitCode); Assert.True(failure.Text.Contains("Injected fixture failure"), failure.Text);
        Assert.Contains("COMMITTED 23", failure.Text); Assert.Contains("COMMITTED 24", failure.Text);
        Assert.DoesNotContain("COMMITTED 26", failure.Text); Assert.Equal(24, await Count());
        await using (var rollbackCheck = sqlConnection.CreateCommand())
        {
            rollbackCheck.CommandText = "SELECT COL_LENGTH('PhanCongCa','ChoPhepNhanDen')";
            Assert.IsType<DBNull>(await rollbackCheck.ExecuteScalarAsync());
        }

        // Reproduce the original preview's new-column binding bug on this test schema only.
        var original = await File.ReadAllTextAsync(Path.Combine(directory, "somee-22-to-26.preview.sql"));
        var phase3 = Regex.Split(original, @"(?m)^BEGIN TRANSACTION;\s*")[3];
        phase3 = "BEGIN TRANSACTION;\n" + Regex.Replace(phase3, @"\s*GO\s*$", "");
        var bindingError = await Assert.ThrowsAsync<SqlException>(() => db.Database.ExecuteSqlRawAsync(phase3));
        Assert.Equal(207, bindingError.Number);
        await db.Database.ExecuteSqlRawAsync("IF XACT_STATE()<>0 ROLLBACK");
        Assert.Equal(24, await Count());
        var resumed = await SqlcmdAsync(reviewed, server, target, 24);
        Assert.True(resumed.ExitCode == 0, resumed.Text); Assert.Equal(26, await Count());
        var archiveCount = await db.RoleMigrationArchives.CountAsync();
        var repeated = await SqlcmdAsync(reviewed, server, target, 26);
        Assert.True(repeated.ExitCode == 0, repeated.Text); Assert.DoesNotContain("COMMITTED", repeated.Text);
        Assert.Equal(archiveCount, await db.RoleMigrationArchives.CountAsync());
        db.ChangeTracker.Clear();
        Assert.Equal(new[] { "ADMIN", "CUSTOMER", "SHIPPER" }, await db.Roles.OrderBy(r => r.NormalizedName).Select(r => r.NormalizedName).ToArrayAsync());
        Assert.Equal("Shipper", (await db.NhanViens.FindAsync("FIXTURE_E"))!.ChucVu);
        Assert.Single(await db.UserRoles.Where(r => r.UserId == "FIXTURE_U").ToListAsync());
        Assert.Contains(await db.RoleMigrationArchives.ToListAsync(), a => a.LoaiDuLieu == "RoleClaim" && a.DuLieuJson.Contains("legacy_warehouse"));
        Assert.Equal(new[] { "Employee", "JourneyState", "Membership", "Role", "RoleClaim" }, await db.RoleMigrationArchives.Select(a => a.LoaiDuLieu).Distinct().OrderBy(t => t).ToArrayAsync());
        Assert.Equal(2, await db.DonHangs.CountAsync()); Assert.Equal(3, await db.HanhTrinhDonHangs.CountAsync());
        Assert.Equal("Chờ Admin xuất kho", (await db.HanhTrinhDonHangs.FindAsync("FIXTURE_HW"))!.TrangThai);
        var stock = Assert.Single(await db.TonKhos.ToListAsync());
        Assert.Equal(3, stock.SoLuongKienHang); Assert.Equal("Trong kho", stock.TrangThai); Assert.Equal(1, stock.KhoiLuongThucTe);
        var order = (await db.DonHangs.FindAsync("FIXTURE_O"))!;
        Assert.Equal(2, order.SoLanGiaoKhach); Assert.Equal(12345, order.PhiGiaoHang);
        Assert.Equal(new int?[] { 1, 2 }, await db.HanhTrinhDonHangs.Where(h => h.MaDonHang == "FIXTURE_O").OrderBy(h => h.MaHanhTrinh).Select(h => h.LanGiao).ToArrayAsync());
        Assert.Equal("Thành công", (await db.HanhTrinhDonHangs.FindAsync("FIXTURE_H2"))!.TrangThai);
        var payment = (await db.ThanhToans.FindAsync("FIXTURE_P"))!;
        Assert.Equal(100, payment.SoTienThanhToan); Assert.Null(payment.CodCollected); Assert.Null(payment.CodExpected); Assert.Null(payment.CodJourneyId); Assert.Equal(0, payment.CodRevision);
        Assert.Empty(await db.CodDocuments.ToListAsync()); Assert.Empty(await db.CodEntries.ToListAsync());
        await db.Database.ExecuteSqlRawAsync("DBCC CHECKCONSTRAINTS WITH ALL_CONSTRAINTS");
        output.WriteLine("Verified SQLCMD target/history/schema gates, phase rollback, commit journal, resume, rerun, original error 207, legacy success/ties and unchanged COD.");
    }

    internal static async Task<(int ExitCode, string Text)> SqlcmdAsync(string file, string server, string target, int count, string expectedDatabase = null)
    {
        Assert.Matches(@"^SDMS_(MigrationReview_Test|Acceptance)_[a-f0-9]{10}$", target);
        var start = new ProcessStartInfo("sqlcmd") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var argument in new[] { "-S", @".\SQLEXPRESS", "-E", "-d", target, "-b", "-V", "11", "-f", "65001", "-i", file, "-v",
            "ExpectedServer=" + server, "ExpectedDatabase=" + (expectedDatabase ?? target), "ExpectedAppliedCount=" + count }) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromMinutes(2));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { process.Kill(entireProcessTree: true); throw; }
        return (process.ExitCode, await stdout + await stderr);
    }
}
