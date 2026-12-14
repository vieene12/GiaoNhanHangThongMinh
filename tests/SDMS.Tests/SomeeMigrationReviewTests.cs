using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using SDMS.Data;
using SDMS.Data.Migrations;
using Xunit;

namespace SDMS.Tests;

public class SomeeMigrationReviewTests
{
    internal static string Root
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SDMS.csproj"))) directory = directory.Parent;
            return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
        }
    }

    private static ApplicationDbContext ModelOnly() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseSqlServer("Server=127.0.0.1,1;Database=OfflineModel;Integrated Security=true;Connect Timeout=1").Options);

    [Fact]
    public void All_designer_models_match_their_DDL_and_latest_snapshot_matches_runtime()
    {
        using var db = ModelOnly();
        var assembly = db.GetService<IMigrationsAssembly>();
        var initializer = db.GetService<IModelRuntimeInitializer>();
        var differ = db.GetService<IMigrationsModelDiffer>();
        var phases = new List<object>();
        var migrations = assembly.Migrations.OrderBy(m => m.Key).ToArray();
        Assert.Equal(26, migrations.Length);
        IModel previous = null;
        foreach (var (entry, index) in migrations.Select((m, i) => (m, i)))
        {
            var migration = assembly.CreateMigration(entry.Value, db.Database.ProviderName!);
            var model = initializer.Initialize(migration.TargetModel, designTime: true);
            // Migration 15 is SQL-only and predates a Designer; it retains the previous schema.
            if (!model.GetEntityTypes().Any() && migration.UpOperations.All(o => o is SqlOperation)) model = previous!;
            if (index >= 22)
            {
                var expected = differ.GetDifferences(previous!.GetRelationalModel(), model.GetRelationalModel());
                var generator = db.GetService<IMigrationsSqlGenerator>();
                string Ddl(IReadOnlyList<MigrationOperation> operations)
                {
                    var sql = string.Join("\n", generator.Generate(operations.Where(o => o is not SqlOperation).ToArray(), model).Select(c => c.CommandText));
                    // Relational column/constraint order is not part of the schema contract.
                    sql = Regex.Replace(sql, @"CREATE TABLE [^\r\n]+\r?\n(?<body>[\s\S]*?)\);", match =>
                        match.Value.Split('\n')[0].Trim() + " " + string.Join(" ", match.Groups["body"].Value.Split('\n')
                            .Select(line => line.Trim().TrimEnd(',')).Where(line => line.Length > 0).OrderBy(line => line, StringComparer.Ordinal)) + ");");
                    sql = Regex.Replace(sql, @"@var\d*\b", "@var");
                    return string.Join("\n", sql.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).OrderBy(line => line, StringComparer.Ordinal));
                }
                Assert.Equal(Ddl(expected), Ddl(migration.UpOperations));
                Assert.All(migration.DownOperations, op => Assert.StartsWith("THROW 51000", Assert.IsType<SqlOperation>(op).Sql));
                Assert.Single(migration.DownOperations);
            }
            if (index >= 13)
            {
                phases.Add(new { Phase = index + 1, MigrationId = entry.Key,
                    SqlCommands = db.GetService<IMigrationsSqlGenerator>().Generate(migration.UpOperations, model, MigrationsSqlGenerationOptions.Script).Select(c => c.CommandText).ToArray(),
                    Tables = model.GetRelationalModel().Tables.Select(t => new
                {
                    t.Name, Schema = t.Schema ?? "dbo",
                    Columns = t.Columns.Select(c => new { c.Name, Type = c.StoreType, c.IsNullable,
                        Identity = c.PropertyMappings.Any(p => p.Property.FindAnnotation("SqlServer:ValueGenerationStrategy")?.Value?.ToString() == "IdentityColumn"),
                        c.DefaultValue, c.DefaultValueSql }).ToArray(),
                    Keys = t.UniqueConstraints.Select(k => new { k.Name, Primary = k == t.PrimaryKey, Columns = k.Columns.Select(c => c.Name).ToArray() }).ToArray(),
                    Indexes = t.Indexes.Select(i => new { i.Name, i.IsUnique, i.Filter, Columns = i.Columns.Select(c => c.Name).ToArray() }).ToArray(),
                    ForeignKeys = t.ForeignKeyConstraints.Select(f => new { f.Name, Columns = f.Columns.Select(c => c.Name).ToArray(),
                        Target = f.PrincipalTable.Name, TargetSchema = f.PrincipalTable.Schema ?? "dbo", TargetColumns = f.PrincipalColumns.Select(c => c.Name).ToArray(),
                        Delete = f.OnDeleteAction.ToString() }).ToArray(),
                    Checks = t.CheckConstraints.Select(c => new { c.Name, c.Sql }).ToArray()
                }).ToArray() });
            }
            previous = model;
        }
        var snapshot = initializer.Initialize(assembly.ModelSnapshot!.Model, designTime: true);
        Assert.Empty(differ.GetDifferences(previous!.GetRelationalModel(), snapshot.GetRelationalModel()));
        Assert.Empty(differ.GetDifferences(snapshot.GetRelationalModel(), db.GetService<IDesignTimeModel>().Model.GetRelationalModel()));
        var export = Environment.GetEnvironmentVariable("SDMS_MIGRATION_REVIEW_METADATA");
        if (!string.IsNullOrEmpty(export)) File.WriteAllText(export, JsonSerializer.Serialize(phases, new JsonSerializerOptions { WriteIndented = true }));
    }

    [LocalSqlServerFact]
    public async Task Role_guards_reject_ambiguous_data_without_converting_or_archiving_it()
    {
        var options = await NewDatabaseAsync();
        await using var db = new ApplicationDbContext(options);
        await db.GetService<IMigrator>().MigrateAsync("20261203092534_AddTransferStageDiscrepancies");
        var sql = new MergeShipperRolesAndSeparateDeliveryHandover().UpOperations.OfType<SqlOperation>().Last().Sql;
        sql = sql[..sql.IndexOf("INSERT INTO [LuuTruChuyenDoiVaiTro]", StringComparison.Ordinal)];
        var scenarios = new[]
        {
            ("INSERT INTO VaiTro (MaVaiTro,TenVaiTro) VALUES ('BAD_NULL','Unknown')", "Có vai trò"),
            ("DROP INDEX RoleNameIndex ON VaiTro; INSERT INTO VaiTro (MaVaiTro,TenVaiTroChuanHoa) SELECT 'BAD_DUP',TenVaiTroChuanHoa FROM VaiTro WHERE TenVaiTroChuanHoa='WAREHOUSESHIPPER'", "Duplicate normalized"),
            ("INSERT INTO VaiTro (MaVaiTro,TenVaiTroChuanHoa) VALUES ('SDMS_ROLE_SHIPPER','ADMIN')", "Fixed role ID"),
            ("INSERT INTO NhanVien (MaNhanVien,HoTen,ChucVu,NgaySinh) VALUES ('NO_USER','Fixture','WarehouseStaff','1990-01-01')", "no linked user"),
            ("INSERT INTO NguoiDung (MaNguoiDung,HoTen,XacNhanEmail,XacNhanSoDienThoai,KichHoatHaiLop,ChoPhepKhoa,SoLanDangNhapSai) VALUES ('U','Fixture',0,0,0,0,0); INSERT INTO NguoiDung_VaiTro SELECT 'U',MaVaiTro FROM VaiTro WHERE TenVaiTroChuanHoa='WAREHOUSESHIPPER'", "no employee profile"),
            ("INSERT INTO NguoiDung (MaNguoiDung,HoTen,XacNhanEmail,XacNhanSoDienThoai,KichHoatHaiLop,ChoPhepKhoa,SoLanDangNhapSai) VALUES ('U','Fixture',0,0,0,0,0); INSERT INTO NhanVien (MaNhanVien,UserId,HoTen,ChucVu,NgaySinh) VALUES ('E','U','Fixture','Manager','1990-01-01')", "chưa đồng bộ"),
            ("INSERT INTO NguoiDung (MaNguoiDung,HoTen,XacNhanEmail,XacNhanSoDienThoai,KichHoatHaiLop,ChoPhepKhoa,SoLanDangNhapSai) VALUES ('U','Fixture',0,0,0,0,0); INSERT INTO NhanVien (MaNhanVien,UserId,HoTen,ChucVu,NgaySinh) VALUES ('E','U','Fixture','Shipper','1990-01-01'); INSERT INTO VaiTro (MaVaiTro,TenVaiTroChuanHoa) VALUES ('A','ADMIN'); INSERT INTO NguoiDung_VaiTro SELECT 'U',MaVaiTro FROM VaiTro WHERE TenVaiTroChuanHoa IN ('WAREHOUSESHIPPER','ADMIN')", "đồng thời")
        };
        foreach (var (fixture, message) in scenarios)
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync(fixture);
            var error = await Assert.ThrowsAsync<SqlException>(() => db.Database.ExecuteSqlRawAsync(sql));
            Assert.Equal(51000, error.Number);
            Assert.Contains(message, error.Message);
            await transaction.RollbackAsync();
        }
        Assert.Equal(22, (await db.Database.GetAppliedMigrationsAsync()).Count());
        Assert.Empty(await db.Users.ToListAsync());
    }

    [LocalSqlServerFact]
    public async Task Duplicate_stock_journeys_and_ambiguous_history_are_blocked_without_repair()
    {
        var options = await NewDatabaseAsync();
        await using var db = new ApplicationDbContext(options);
        await db.GetService<IMigrator>().MigrateAsync("20261203092534_AddTransferStageDiscrepancies");
        db.Users.Add(new SDMS.Models.ApplicationUser { Id = "GUARD_U", FullName = "Fixture" });
        db.NhanViens.Add(new SDMS.Models.NhanVien { MaNhanVien = "GUARD_E", UserId = "GUARD_U", HoTen = "Fixture", ChucVu = "WarehouseShipper", NgaySinh = new DateTime(1990, 1, 1) });
        db.KhachHangs.Add(new SDMS.Models.KhachHang { MaKhachHang = "GUARD_C", HoTen = "Fixture", SoDienThoai = "0900000000" });
        db.KhoHangs.AddRange(new SDMS.Models.KhoHang { MaKhoHang = "GUARD_K1", TenKho = "Fixture" }, new SDMS.Models.KhoHang { MaKhoHang = "GUARD_K2", TenKho = "Fixture" });
        var role = await db.Roles.SingleAsync(r => r.NormalizedName == "WAREHOUSESHIPPER");
        db.UserRoles.Add(new Microsoft.AspNetCore.Identity.IdentityUserRole<string> { UserId = "GUARD_U", RoleId = role.Id });
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync("""
            INSERT DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,TongKhoiLuong,PhiGiaoHang,SoTienCOD,TrangThaiDonHang,ThoiGianTao)
            VALUES (N'GUARD_O',N'GUARD_C',N'Fixture',N'0900000001',1,100,100,N'Đã phân công',GETDATE());
            """);
        var roleSql = new MergeShipperRolesAndSeparateDeliveryHandover().UpOperations.OfType<SqlOperation>().Last().Sql;
        roleSql = roleSql[..roleSql.IndexOf("INSERT INTO [LuuTruChuyenDoiVaiTro]", StringComparison.Ordinal)];
        var journeyInsert = "INSERT HanhTrinhDonHang (MaHanhTrinh,MaDonHang,MaNhanVien,ThoiGianTiepNhan,TrangThai) VALUES ";
        var cases = new[]
        {
            (journeyInsert + "('H1','GUARD_O','GUARD_E',GETDATE(),N'Chờ Admin xuất kho'),('H2','GUARD_O','GUARD_E',GETDATE(),N'Đang giao')",
                new MergeShipperRolesAndSeparateDeliveryHandover().UpOperations.OfType<SqlOperation>().First().Sql, "Duplicate active journeys"),
            ("INSERT TonKho (MaKhoHang,MaDonHang,SoLuongKienHang,KhoiLuongThucTe,TrangThai,ThoiGianCapNhat) VALUES ('GUARD_K1','GUARD_O',1,1,N'Tạm giữ',GETDATE()),('GUARD_K2','GUARD_O',1,1,N'Tạm giữ',GETDATE())",
                new AddWarehouseInspectionAndFeeApproval().UpOperations.OfType<SqlOperation>().First().Sql, "Duplicate held inventory"),
            (journeyInsert + "('H1','GUARD_O','GUARD_E',GETDATE(),N'Thất bại')",
                new CompleteDeliveryShiftOperations().UpOperations.OfType<SqlOperation>().First().Sql, "Unrecognized historical"),
            ("ALTER TABLE HanhTrinhDonHang ALTER COLUMN ThoiGianTiepNhan datetime2 NULL; " + journeyInsert + "('H1','GUARD_O','GUARD_E',NULL,N'Thành công')",
                new CompleteDeliveryShiftOperations().UpOperations.OfType<SqlOperation>().First().Sql, "no acceptance time"),
            ("ALTER TABLE NhanVien ALTER COLUMN ChucVu nvarchar(50) NULL; UPDATE NhanVien SET ChucVu=NULL WHERE MaNhanVien='GUARD_E'",
                roleSql, "chưa đồng bộ"),
            ("INSERT VaiTro (MaVaiTro,TenVaiTroChuanHoa) VALUES ('BLOCK_SHIPPER','SHIPPER'); INSERT VaiTro_Claim (RoleId,ClaimType,ClaimValue) VALUES ('BLOCK_SHIPPER','permission','fixture')",
                new ReplaceLegacyShipperRoles().UpOperations.OfType<SqlOperation>().Single().Sql,"manual archival review"),
            (journeyInsert + "('H1','GUARD_O','GUARD_E',GETDATE(),N'Đang giao')",
                new AddDeliveryBatches().UpOperations.OfType<SqlOperation>().Single().Sql,"do not fabricate attendance"),
            ("INSERT LenhChuyenKho (MaLenhChuyen,MaDonHang,MaKhoNguon,MaKhoDich,MaShipperLienKho,MaNguoiTao,ThoiGianTao,TrangThai,SoThuTuChang) VALUES ('BLOCK_TRANSFER','GUARD_O','GUARD_K1','GUARD_K2','GUARD_E','GUARD_E',GETDATE(),N'Đang vận chuyển',1)",
                new CompleteInterWarehouseTransferFlow().UpOperations.OfType<SqlOperation>().First().Sql,"do not reset")
        };
        foreach (var (fixture, guard, message) in cases)
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync(fixture);
            var error = await Assert.ThrowsAsync<SqlException>(() => db.Database.ExecuteSqlRawAsync(guard));
            Assert.Equal(51000, error.Number); Assert.Contains(message, error.Message);
            await transaction.RollbackAsync();
        }
        Assert.False(await db.HanhTrinhDonHangs.AnyAsync());
        Assert.False(await db.TonKhos.AnyAsync());
        Assert.Equal(22, (await db.Database.GetAppliedMigrationsAsync()).Count());
    }

    internal static async Task<DbContextOptions<ApplicationDbContext>> NewDatabaseAsync()
    {
        Assert.Equal(@".\SQLEXPRESS", Environment.GetEnvironmentVariable("SDMS_SQL_TEST_SERVER"));
        var connection = new SqlConnectionStringBuilder { DataSource = @".\SQLEXPRESS", InitialCatalog = "master", IntegratedSecurity = true, TrustServerCertificate = true };
        var name = "SDMS_MigrationReview_Test_" + Guid.NewGuid().ToString("N")[..10];
        await using (var master = new SqlConnection(connection.ConnectionString))
        {
            await master.OpenAsync();
            await using var command = master.CreateCommand();
            command.CommandText = $"CREATE DATABASE [{name}]";
            await command.ExecuteNonQueryAsync();
            LocalSqlServerFactAttribute.RecordDatabase(name);
        }
        connection.InitialCatalog = name;
        return new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection.ConnectionString).Options;
    }
}
