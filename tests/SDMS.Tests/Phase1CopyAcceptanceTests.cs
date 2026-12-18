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
        var suppliedBackup = Environment.GetEnvironmentVariable("SDMS_ACCEPTANCE_BACKUP");
        LocalSqlServerFactAttribute.RecordDatabase(database);
        if (!string.IsNullOrWhiteSpace(suppliedBackup))
        {
            Assert.True(Path.IsPathFullyQualified(suppliedBackup) && File.Exists(suppliedBackup), "An existing local backup is required.");
            string dataName = null, logName = null;
            await using (var files = master.CreateCommand())
            {
                files.CommandText = "RESTORE FILELISTONLY FROM DISK=@backup";
                files.Parameters.AddWithValue("@backup", suppliedBackup);
                await using var reader = await files.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    var type = reader.GetString(reader.GetOrdinal("Type"));
                    if (type == "D") { Assert.Null(dataName); dataName = reader.GetString(reader.GetOrdinal("LogicalName")); }
                    if (type == "L") { Assert.Null(logName); logName = reader.GetString(reader.GetOrdinal("LogicalName")); }
                }
            }
            Assert.NotNull(dataName); Assert.NotNull(logName);
            await using var restore = master.CreateCommand();
            restore.CommandTimeout = 120;
            restore.CommandText = """
                RESTORE VERIFYONLY FROM DISK=@backup;
                DECLARE @data nvarchar(4000)=CONVERT(nvarchar(4000),SERVERPROPERTY('InstanceDefaultDataPath'))+N'\'+@name+'.mdf';
                DECLARE @log nvarchar(4000)=CONVERT(nvarchar(4000),SERVERPROPERTY('InstanceDefaultLogPath'))+N'\'+@name+'.ldf';
                RESTORE DATABASE @name FROM DISK=@backup WITH MOVE @logicalData TO @data, MOVE @logicalLog TO @log;
                """;
            restore.Parameters.AddWithValue("@backup", suppliedBackup);
            restore.Parameters.AddWithValue("@name", database);
            restore.Parameters.AddWithValue("@logicalData", dataName);
            restore.Parameters.AddWithValue("@logicalLog", logName);
            await restore.ExecuteNonQueryAsync();
        }
        else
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
        var accounts = await db.Users.AsNoTracking().OrderBy(u => u.Id).Select(u => new { u.Id, u.PasswordHash, u.UserName, u.SecurityStamp, u.ConcurrencyStamp }).ToListAsync();
        var employees = await db.NhanViens.AsNoTracking().OrderBy(n => n.MaNhanVien).Select(n => new { n.MaNhanVien, n.UserId, n.HoTen }).ToListAsync();
        var admins = await db.UserRoles.Where(ur => db.Roles.Any(r => r.Id==ur.RoleId && r.NormalizedName=="ADMIN")).Select(ur=>ur.UserId).OrderBy(id=>id).ToListAsync();
        var donHangsBefore = await db.DonHangs.CountAsync();
        var tonKhosBefore = await db.TonKhos.CountAsync();
        var hanhTrinhsBefore = await db.HanhTrinhDonHangs.CountAsync();
        var xuatKhosBefore = await db.XuatKhos.CountAsync();
        var nhapKhosBefore = await db.NhapKhos.CountAsync();
        // The source may already be current; never downgrade a restored database.
        if (!string.IsNullOrWhiteSpace(suppliedBackup))
        {
            var count = (await db.Database.GetAppliedMigrationsAsync()).Count();
            await db.Database.OpenConnectionAsync();
            await using (var preflight = db.Database.GetDbConnection().CreateCommand())
            {
                preflight.CommandTimeout = 120;
                preflight.CommandText = await File.ReadAllTextAsync(Path.Combine(SomeeMigrationReviewTests.Root,"docs/verification/somee-preflight.reviewed.readonly.sql"));
                await using var reader = await preflight.ExecuteReaderAsync();
                var findings = new System.Collections.Generic.Dictionary<string,long>();
                do
                {
                    if (reader.FieldCount==2 && reader.GetName(1)=="Affected" && await reader.ReadAsync()) findings[reader.GetString(0)]=reader.GetInt64(1);
                    while(await reader.ReadAsync()) { }
                } while(await reader.NextResultAsync());
                output.WriteLine("Restored-backup preflight: "+System.Text.Json.JsonSerializer.Serialize(findings));
                foreach(var name in new[]{"MigrationHistoryNotExactPrefix","UnsupportedMigrationPrefix","MissingAppliedSchemaColumn","NullOrUnknownRole","DuplicateNormalizedRole","FixedRoleIdCollision","ShipperWithAdminOrCustomer","EmployeeRoleMismatch","DuplicateActiveJourneys","DuplicateHeldInventory","UnknownJourneyState"})
                    Assert.True(findings.TryGetValue(name,out var affected) && affected==0,"Preflight blocked: "+name);
            }
            await using var identity = master.CreateCommand();
            identity.CommandText="SELECT CONVERT(nvarchar(128),SERVERPROPERTY('ServerName'))";
            var localServer=(string)(await identity.ExecuteScalarAsync())!;
            var script=Path.Combine(SomeeMigrationReviewTests.Root,$"docs/verification/somee-{count}-to-26.reviewed.sql");
            Assert.True(File.Exists(script),"No reviewed script for the actual migration prefix.");
            var migration=await SomeeReviewedScriptTests.SqlcmdAsync(script,localServer,database,count);
            Assert.True(migration.ExitCode==0,migration.Text);
            output.WriteLine("Restored-backup SQLCMD migration reached 26; original prefix="+count);
        }
        else await db.Database.MigrateAsync();
        await DatabaseSchemaGuard.EnsureCurrentAsync(db);
        Assert.True(accounts.SequenceEqual(await db.Users.AsNoTracking().OrderBy(u => u.Id).Select(u => new { u.Id, u.PasswordHash, u.UserName, u.SecurityStamp, u.ConcurrencyStamp }).ToListAsync()),"Original account authentication fields changed; values withheld.");
        Assert.Equal(admins,await db.UserRoles.Where(ur=>db.Roles.Any(r=>r.Id==ur.RoleId && r.NormalizedName=="ADMIN")).Select(ur=>ur.UserId).OrderBy(id=>id).ToListAsync());
        Assert.Equal(employees, await db.NhanViens.AsNoTracking().OrderBy(n => n.MaNhanVien).Select(n => new { n.MaNhanVien, n.UserId, n.HoTen }).ToListAsync());
        Assert.Equal(new[] { "ADMIN", "CUSTOMER", "SHIPPER" }, await db.Roles.OrderBy(r => r.NormalizedName).Select(r => r.NormalizedName).ToArrayAsync());
        Assert.Equal(donHangsBefore, await db.DonHangs.CountAsync());
        Assert.Equal(tonKhosBefore, await db.TonKhos.CountAsync());
        Assert.Equal(hanhTrinhsBefore, await db.HanhTrinhDonHangs.CountAsync());
        Assert.Equal(xuatKhosBefore, await db.XuatKhos.CountAsync());
        Assert.Equal(nhapKhosBefore, await db.NhapKhos.CountAsync());
        await db.Database.ExecuteSqlRawAsync("DBCC CHECKCONSTRAINTS WITH ALL_CONSTRAINTS");

        // Add isolated UI fixtures only after preservation checks on the current schema.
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
