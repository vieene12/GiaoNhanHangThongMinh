using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;
using Xunit;
using Xunit.Abstractions;

namespace SDMS.Tests;

public class Phase1CopyAcceptanceTests(ITestOutputHelper output)
{
    [LocalSqlServerFact]
    public async Task Local_database_copy_preserves_accounts_and_business_records_after_migration()
    {
        var server = Environment.GetEnvironmentVariable("SDMS_SQL_TEST_SERVER");
        Assert.Equal(@".\SQLEXPRESS", server);
        var database = "SDMS_Acceptance_" + Guid.NewGuid().ToString("N")[..10];
        var masterConnection = $"Server={server};Database=master;Integrated Security=true;TrustServerCertificate=true";
        await using var master = new SqlConnection(masterConnection);
        await master.OpenAsync();
        var backup = "SDMS_acceptance_" + Guid.NewGuid().ToString("N") + ".bak";
        await using (var cmd = master.CreateCommand())
        {
            cmd.CommandTimeout = 120;
            cmd.CommandText = """
                DECLARE @backup nvarchar(4000)=CONVERT(nvarchar(4000),SERVERPROPERTY('InstanceDefaultBackupPath'))+N'\'+@file;
                BACKUP DATABASE [SDMS_Local_Development] TO DISK=@backup WITH COPY_ONLY, CHECKSUM;
                DECLARE @data nvarchar(4000)=CONVERT(nvarchar(4000),SERVERPROPERTY('InstanceDefaultDataPath'))+N'\'+@name+'.mdf';
                DECLARE @log nvarchar(4000)=CONVERT(nvarchar(4000),SERVERPROPERTY('InstanceDefaultLogPath'))+N'\'+@name+'.ldf';
                DECLARE @logicalData nvarchar(128)=(SELECT name FROM sys.master_files WHERE database_id=DB_ID('SDMS_Local_Development') AND type=0);
                DECLARE @logicalLog nvarchar(128)=(SELECT name FROM sys.master_files WHERE database_id=DB_ID('SDMS_Local_Development') AND type=1);
                RESTORE VERIFYONLY FROM DISK=@backup WITH CHECKSUM;
                RESTORE DATABASE @name FROM DISK=@backup WITH MOVE @logicalData TO @data, MOVE @logicalLog TO @log, CHECKSUM;
                """;
            cmd.Parameters.AddWithValue("@file", backup);
            cmd.Parameters.AddWithValue("@name", database);
            await cmd.ExecuteNonQueryAsync();
        }
        var builder = new SqlConnectionStringBuilder(masterConnection) { InitialCatalog = database };
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(builder.ConnectionString).Options;
        await using var db = new ApplicationDbContext(options);
        var accounts = await db.Users.AsNoTracking().OrderBy(u => u.Id).Select(u => new { u.Id, u.PasswordHash, u.UserName }).ToListAsync();
        var employees = await db.NhanViens.AsNoTracking().OrderBy(n => n.MaNhanVien).Select(n => new { n.MaNhanVien, n.UserId, n.HoTen }).ToListAsync();
        await db.GetService<IMigrator>().MigrateAsync("20261207063047_MergeShipperRolesAndSeparateDeliveryHandover");
        Assert.Equal(accounts, await db.Users.AsNoTracking().OrderBy(u => u.Id).Select(u => new { u.Id, u.PasswordHash, u.UserName }).ToListAsync());
        Assert.Equal(employees, await db.NhanViens.AsNoTracking().OrderBy(n => n.MaNhanVien).Select(n => new { n.MaNhanVien, n.UserId, n.HoTen }).ToListAsync());
        Assert.Equal(new[] { "ADMIN", "CUSTOMER", "SHIPPER" }, await db.Roles.OrderBy(r => r.NormalizedName).Select(r => r.NormalizedName).ToArrayAsync());
        Assert.Equal(0, await db.DonHangs.CountAsync());
        Assert.Equal(0, await db.TonKhos.CountAsync());
        Assert.Equal(0, await db.HanhTrinhDonHangs.CountAsync());
        Assert.Equal(0, await db.XuatKhos.CountAsync());
        Assert.Equal(0, await db.NhapKhos.CountAsync());
        await db.Database.ExecuteSqlRawAsync("DBCC CHECKCONSTRAINTS WITH ALL_CONSTRAINTS");

        // Preserve phase 1 assertions, then bring only this restored copy to the current schema for UI fixtures.
        await db.Database.MigrateAsync();
        var password = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(18)) + "aA1!";
        foreach (var role in new[] { RoleNames.Admin, RoleNames.Customer, RoleNames.Shipper })
        {
            var user = new ApplicationUser { Id = "UI_" + role, UserName = "ui-" + role.ToLowerInvariant() + "@sdms.local",
                NormalizedUserName = "UI-" + role.ToUpperInvariant() + "@SDMS.LOCAL", Email = "ui-" + role.ToLowerInvariant() + "@sdms.local",
                NormalizedEmail = "UI-" + role.ToUpperInvariant() + "@SDMS.LOCAL", FullName = "Acceptance " + role,
                SecurityStamp = Guid.NewGuid().ToString(), ConcurrencyStamp = Guid.NewGuid().ToString() };
            user.PasswordHash = new PasswordHasher<ApplicationUser>().HashPassword(user, password);
            db.Users.Add(user);
            db.UserRoles.Add(new IdentityUserRole<string> { UserId = user.Id, RoleId = (await db.Roles.SingleAsync(r => r.Name == role)).Id });
            if (role == RoleNames.Customer)
                db.KhachHangs.Add(new KhachHang { MaKhachHang = "UI_CUSTOMER", UserId = user.Id, HoTen = user.FullName,
                    SoDienThoai = "0900011100", DiaChi = "Quận 1, TP. Hồ Chí Minh" });
            else db.NhanViens.Add(new NhanVien { MaNhanVien = "UI_" + role.ToUpperInvariant(), UserId = user.Id,
                HoTen = user.FullName, ChucVu = role, NgaySinh = new DateTime(1990, 1, 1), TrangThaiLamViec = "Đang làm việc" });
        }
        var outsider=new ApplicationUser {Id="UI_Customer2",UserName="ui-customer2@sdms.local",NormalizedUserName="UI-CUSTOMER2@SDMS.LOCAL",Email="ui-customer2@sdms.local",NormalizedEmail="UI-CUSTOMER2@SDMS.LOCAL",FullName="Other acceptance customer",SecurityStamp=Guid.NewGuid().ToString(),ConcurrencyStamp=Guid.NewGuid().ToString()};
        outsider.PasswordHash=new PasswordHasher<ApplicationUser>().HashPassword(outsider,password);db.Users.Add(outsider);
        db.UserRoles.Add(new IdentityUserRole<string>{UserId=outsider.Id,RoleId=(await db.Roles.SingleAsync(r=>r.Name==RoleNames.Customer)).Id});
        db.KhachHangs.Add(new KhachHang{MaKhachHang="UI_CUSTOMER2",UserId=outsider.Id,HoTen=outsider.FullName,SoDienThoai="0900011199",DiaChi="Other test address"});
        db.KhoHangs.AddRange(new KhoHang { MaKhoHang = "UI_K1", TenKho = "Acceptance source", TrangThai = "Hoạt động" },
            new KhoHang { MaKhoHang = "UI_K2", TenKho = "Acceptance destination", TrangThai = "Hoạt động" });
        db.TuyenGiaos.Add(new TuyenGiao { MaTuyen = "UI_ROUTE", TenTuyen = "Acceptance route", KhuVuc = "TP. Hồ Chí Minh" });
        db.PhanCongKhos.Add(new PhanCongKho { MaPhanCongKho = "UI_PK", MaNhanVien = "UI_SHIPPER", MaKhoHang = "UI_K1", NgayBatDau = DateTime.Today.AddDays(-1) });
        db.PhanCongTuyens.Add(new PhanCongTuyen { MaPhanCongTuyen = "UI_PT", MaNhanVien = "UI_SHIPPER", MaTuyen = "UI_ROUTE", NgayBatDau = DateTime.Today.AddDays(-1) });
        db.CaLamViecs.Add(new CaLamViec { MaCa = "UI_CA", TenCa = "Acceptance full day", GioBatDau = DateTime.Today, GioKetThuc = DateTime.Today.AddDays(1).AddSeconds(-1) });
        db.PhanCongCas.Add(new PhanCongCa { MaPhanCongCa = "UI_PC", MaCa = "UI_CA", MaNhanVien = "UI_SHIPPER", NgayLam = DateTime.Today, TrangThai = ShiftAssignmentState.Scheduled });
        await db.SaveChangesAsync();
        var fixture = Environment.GetEnvironmentVariable("SDMS_ACCEPTANCE_FIXTURE");
        if (!string.IsNullOrEmpty(fixture))
            await File.WriteAllTextAsync(fixture, System.Text.Json.JsonSerializer.Serialize(new { database, connection = builder.ConnectionString, password }));
        output.WriteLine("Restored copy retained: " + database + "; original account credentials and employee identifiers preserved; original business tables empty; UI fixtures added only after checks.");
    }
}
