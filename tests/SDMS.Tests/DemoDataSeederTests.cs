#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Threading;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using SDMS.Areas.Identity.Pages.Account;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;
using Xunit;
using Xunit.Abstractions;

namespace SDMS.Tests;

public sealed class DemoDataSeederTests(ITestOutputHelper output)
{
    [Fact]
    public void Options_and_address_snapshot_are_explicit_and_valid()
    {
        Assert.Throws<ArgumentException>(() => DemoSeedOptions.Parse(["--seed-demo"]));
        Assert.Throws<ArgumentException>(() => DemoSeedOptions.Parse(["--database"]));
        Assert.Throws<ArgumentException>(() => DemoSeedOptions.Parse(["--database", "Demo", "--order", "1500"]));
        Assert.Throws<ArgumentException>(() => DemoSeedOptions.Parse(["--database", "Demo", "--database", "Other"]));
        var options = DemoSeedOptions.Parse(["--seed-demo", "--database", "Demo"]);
        Assert.Equal(1000, options.Orders);
        Assert.Equal(new DateTime(2026, 12, 13, 16, 0, 0), options.Snapshot);
        var addresses = DemoDataSeeder.Addresses();
        Assert.Equal(63, addresses.Length);
        Assert.Equal(63, addresses.Select(a => a.ProvinceCode).Distinct().Count());
        Assert.Equal("Thành phố Hà Nội", addresses[0].ProvinceName);
        Assert.Contains(addresses, a => a.ProvinceName == "Thành phố Hồ Chí Minh");
        Assert.All(addresses, a =>
        {
            Assert.False(string.IsNullOrWhiteSpace(a.WardCode));
            Assert.False(a.Full.Contains('�') || a.Full.Contains('Ã'));
            Assert.True(a.Full.Length < 255);
        });
    }

    [LocalSqlServerFact]
    public async Task Local_1000_snapshot_preserves_rules_and_demo_logins()
    {
        var server = Environment.GetEnvironmentVariable("SDMS_SQL_TEST_SERVER")!;
        Assert.Contains(server, new[] { @".\SQLEXPRESS", @"localhost\SQLEXPRESS", "localhost", "127.0.0.1" });
        var name = "SDMS_DemoSeed_Test_" + Guid.NewGuid().ToString("N")[..12];
        var cs = new SqlConnectionStringBuilder { DataSource = server, InitialCatalog = "master", IntegratedSecurity = true, TrustServerCertificate = true };
        await using var master = new SqlConnection(cs.ConnectionString);
        await master.OpenAsync();
        var created = false;
        var report = new List<object>();
        try
        {
            await using (var create = master.CreateCommand())
            {
                create.CommandText = $"CREATE DATABASE [{name}];";
                await create.ExecuteNonQueryAsync();
                created = true;
                LocalSqlServerFactAttribute.RecordDatabase(name);
                create.CommandText = $"ALTER DATABASE [{name}] SET RECOVERY SIMPLE; ALTER DATABASE [{name}] MODIFY FILE (NAME=N'{name}', FILEGROWTH=1MB); ALTER DATABASE [{name}] MODIFY FILE (NAME=N'{name}_log', FILEGROWTH=1MB); ALTER DATABASE [{name}] MODIFY FILE (NAME=N'{name}', MAXSIZE=30MB); ALTER DATABASE [{name}] MODIFY FILE (NAME=N'{name}_log', MAXSIZE=30MB);";
                await create.ExecuteNonQueryAsync();
            }
            cs.InitialCatalog = name;
            var services = new ServiceCollection();
            var probe = new SeederQueryProbe { KillerConnectionString = new SqlConnectionStringBuilder(cs.ConnectionString) { InitialCatalog = "master" }.ConnectionString };
            services.AddLogging();
            services.AddDataProtection().UseEphemeralDataProtectionProvider();
            services.AddDbContext<ApplicationDbContext>(o => o.UseSqlServer(cs.ConnectionString, s => s.CommandTimeout(30).MaxBatchSize(100)).AddInterceptors(probe));
            services.AddIdentity<ApplicationUser, IdentityRole>(o => o.Password.RequiredLength = 8).AddEntityFrameworkStores<ApplicationDbContext>();
            services.ConfigureApplicationCookie(o => o.Events.OnValidatePrincipal = AccountSessionValidation.ValidateAsync);
            await using var provider = services.BuildServiceProvider();
            await using var scope = provider.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.MigrateAsync();
            Assert.Equal(27, (await db.Database.GetAppliedMigrationsAsync()).Count());
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            foreach (var role in new[] { RoleNames.Admin, RoleNames.Shipper, RoleNames.Customer })
                if (!await roles.RoleExistsAsync(role)) Assert.True((await roles.CreateAsync(new IdentityRole(role))).Succeeded);
            var admin = new ApplicationUser { Id = "existing-admin", UserName = "existing-admin@sdms.example",
                Email = "existing-admin@sdms.example", FullName = "Existing Admin", EmailConfirmed = true };
            Assert.True((await users.CreateAsync(admin, "Local-only.Admin!2026")).Succeeded);
            Assert.True((await users.AddToRoleAsync(admin, RoleNames.Admin)).Succeeded);
            db.NhanViens.Add(new NhanVien { MaNhanVien = "EXISTING_ADMIN", UserId = admin.Id, HoTen = admin.FullName,
                ChucVu = RoleNames.Admin, NgaySinh = new DateTime(1980, 1, 1), TrangThaiLamViec = "Đang làm việc" });
            await db.SaveChangesAsync();
            var before = AdminFingerprint(db);
            var stages = new List<string>();
            var seeder = new DemoDataSeeder(db, users, stages.Add);
            var options = new DemoSeedOptions(name);
            Assert.Equal(1000, options.Orders);
            await Assert.ThrowsAsync<InvalidOperationException>(() => seeder.RunAsync(options with { Database = "wrong-database" }, "Demo123@"));
            var validator = new RejectSixthUser();
            users.UserValidators.Add(validator);
            await Assert.ThrowsAsync<InvalidOperationException>(() => seeder.RunAsync(options, "Demo123@"));
            users.UserValidators.Remove(validator);
            Assert.Equal(1, await db.Users.CountAsync());
            Assert.Equal(1, await db.NhanViens.CountAsync());
            Assert.Empty(await db.DonHangs.ToListAsync());
            Assert.False(await db.NhatKyHeThongs.AnyAsync(n => n.MaNhatKy == DemoDataSeeder.Marker));
            Assert.Equal(before, AdminFingerprint(db));
            async Task AssertNothingCommitted()
            {
                db.ChangeTracker.Clear();
                Assert.Equal(1, await db.Users.CountAsync());
                Assert.Equal(1, await db.NhanViens.CountAsync());
                Assert.Empty(await db.DonHangs.ToListAsync());
                Assert.Empty(await db.KhoHangs.ToListAsync());
                Assert.Empty(await db.KhachHangs.ToListAsync());
                Assert.Empty(await db.CodEntries.ToListAsync());
                Assert.False(await db.NhatKyHeThongs.AnyAsync(n => n.MaNhatKy == DemoDataSeeder.Marker));
                Assert.Equal(before, AdminFingerprint(db));
            }
            // Timeout -2 with XACT_ABORT ON: SQL Server aborts the transaction on the attention signal.
            probe.Fault = SeederFault.XactAbortTimeout;
            var timeout = await Assert.ThrowsAsync<SqlException>(() => seeder.RunAsync(options, "Demo123@"));
            Assert.Equal(-2, timeout.Number);
            Assert.Equal(1000, probe.OrdersBeforeTimeout);
            Assert.Contains(stages, s => s.Contains("FAILED validate.orders page=1") && s.Contains("sql_error=-2"));
            Assert.Contains(stages, s => s.Contains("ROLLBACK confirmed"));
            await AssertNothingCommitted();
            var timeoutStages = stages.ToArray();
            stages.Clear();
            // Session killed by SQL Server mid-transaction: rollback call cannot succeed; state must be verified server-side.
            probe.Fault = SeederFault.KillSession;
            var killed = await Record.ExceptionAsync(() => seeder.RunAsync(options, "Demo123@"));
            Assert.NotNull(killed);
            Assert.IsNotType<AggregateException>(killed);
            Assert.True(probe.KilledSession > 0);
            Assert.Contains(stages, s => s.Contains("FAILED validate.orders page=1"));
            Assert.Contains(stages, s => s.Contains("ROLLBACK call failed"));
            Assert.Contains(stages, s => s.Contains("post-failure check demo_rows=0"));
            Assert.Contains(stages, s => s.Contains("ROLLBACK confirmed by server state"));
            await AssertNothingCommitted();
            var killStages = stages.ToArray();
            await db.Database.ExecuteSqlRawAsync("CHECKPOINT;");
            stages.Clear();
            probe.Commands.Clear();
            probe.ResetWrites();
            var result = await seeder.RunAsync(options, "Demo123@");
            output.WriteLine(result);
            Assert.StartsWith("Seeded 1000 orders", result);
            var seedCommands = probe.Commands.ToArray();
            var seedStages = stages.ToArray();
            Assert.Single(db.ChangeTracker.Entries());
            Assert.All(seedCommands, c => Assert.Equal(30, c.TimeoutSeconds));
            Assert.All(seedCommands.Where(c => c.Tag == "SDMS.DemoSeed.Validate.Orders"), c => Assert.True(c.Columns <= 16, c.Tag));
            Assert.All(seedCommands.Where(c => c.Tag == "SDMS.DemoSeed.Validate.CodAccounts"), c => Assert.True(c.Columns <= 10, c.Tag));
            Assert.DoesNotContain(seedCommands, c => c.Sql.Contains("CanCuTinhPhi") || c.Sql.Contains("RowVersion"));
            Assert.DoesNotContain(stages, s => s.Contains("Demo123@"));
            db.ChangeTracker.Clear();
            Assert.Equal(before, AdminFingerprint(db));
            Assert.Equal(31, await db.Users.CountAsync());
            Assert.Equal(3, await db.Roles.CountAsync());
            await seeder.ValidateAsync(options);
            await CheckScenariosAsync(db, options);
            var digest = await DigestAsync(db);
            Assert.Equal("66F288A20B76D5C148552A0985C9771EFEF685E3F8A7F6DA58F4035D4CA1AAD3", digest);
            var rowsBefore = await db.NhatKyHeThongs.CountAsync();
            Assert.StartsWith("Already seeded:", await seeder.RunAsync(options, "Ignored.OnRepeat!2026"));
            Assert.Equal(rowsBefore, await db.NhatKyHeThongs.CountAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => seeder.RunAsync(options with { Seed = options.Seed + 1 }, "Demo123@"));
            Assert.Equal(digest, await DigestAsync(db));
            await db.Database.OpenConnectionAsync();
            await using (var command = db.Database.GetDbConnection().CreateCommand())
            {
                command.CommandText = "DBCC CHECKCONSTRAINTS WITH ALL_CONSTRAINTS;";
                await using var reader = await command.ExecuteReaderAsync();
                Assert.False(await reader.ReadAsync());
            }
            var loginResults = new List<object>();
            foreach (var account in new[] { (Email: "demo.shipper01@sdms.example", Role: RoleNames.Shipper),
                (Email: "demo.customer01@sdms.example", Role: RoleNames.Customer) })
            {
                await using var loginScope = provider.CreateAsyncScope();
                var http = new DefaultHttpContext { RequestServices = loginScope.ServiceProvider };
                http.Request.Scheme = "https";
                var signIn = loginScope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>();
                signIn.Context = http;
                var login = new LoginModel(signIn, loginScope.ServiceProvider.GetRequiredService<ILogger<LoginModel>>(),
                    loginScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
                    loginScope.ServiceProvider.GetRequiredService<ApplicationDbContext>())
                {
                    PageContext = new PageContext { HttpContext = http },
                    Input = new LoginModel.InputModel { Identifier = account.Email, Password = "Demo123@" }
                };
                var action = Assert.IsType<LocalRedirectResult>(await login.OnPostAsync("/"));
                Assert.Equal("/", action.Url);
                var cookie = Assert.Single(http.Response.Headers.SetCookie, c => c!.StartsWith(".AspNetCore.Identity.Application=", StringComparison.Ordinal));
                await using var verifyScope = provider.CreateAsyncScope();
                var verify = new DefaultHttpContext { RequestServices = verifyScope.ServiceProvider };
                verify.Request.Scheme = "https";
                verifyScope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>().Context = verify;
                verify.Request.Headers.Cookie = cookie!.Split(';')[0];
                var authenticated = await verify.AuthenticateAsync(IdentityConstants.ApplicationScheme);
                Assert.True(authenticated.Succeeded);
                Assert.True(authenticated.Principal!.IsInRole(account.Role));
                loginResults.Add(new { account.Email, account.Role, Login = "PASS", Cookie = "PASS" });
            }
            Assert.Equal(before, AdminFingerprint(db));
            var size = await DemoDataSeeder.SizeAsync(db);
            Assert.True(size.DataUsedMB < 30 && size.DataAllocatedMB <= 30 && size.LogUsedMB < 30 && size.LogAllocatedMB <= 30, size.ToString());
            var counts = new { Shippers = await db.NhanViens.CountAsync(n => n.ChucVu == RoleNames.Shipper),
                Customers = await db.KhachHangs.CountAsync(), Warehouses = await db.KhoHangs.CountAsync(), Orders = await db.DonHangs.CountAsync(),
                Inspections = await db.GoodsInspections.CountAsync(), Imports = await db.NhapKhos.CountAsync(), Exports = await db.XuatKhos.CountAsync(),
                Journeys = await db.HanhTrinhDonHangs.CountAsync(), Transfers = await db.LenhChuyenKhos.CountAsync(),
                Discrepancies = await db.SaiLechBanGiaos.CountAsync(), Handovers = await db.TaskHandovers.CountAsync(),
                CodAccounts = await db.ThanhToans.CountAsync(), CodDocuments = await db.CodDocuments.CountAsync(), CodEntries = await db.CodEntries.CountAsync() };
            Assert.Equivalent(new { Shippers = 10, Customers = 20, Warehouses = 63, Orders = 1000, Inspections = 1000,
                Imports = 1101, Exports = 928, Journeys = 918, Transfers = 12, Discrepancies = 11, Handovers = 95,
                CodAccounts = 779, CodDocuments = 714, CodEntries = 2344 }, counts, strict: true);
            var pending = await db.DonHangs.FirstAsync(o => o.TrangThaiXacNhanPhi == WarehouseRules.AwaitingApproval);
            var owner = await db.KhachHangs.SingleAsync(c => c.MaKhachHang == pending.MaKhachHang);
            Assert.Null(await new WarehouseInspectionService(db).DecideFeeAsync(pending.MaDonHang, owner.UserId!, pending.PhienBanPhi, true));
            var declined = await db.DonHangs.FirstAsync(o => o.TrangThaiXacNhanPhi == WarehouseRules.Declined);
            Assert.NotNull(await new WarehouseInspectionService(db).ReturnAtCounterAsync(declined.MaDonHang, "EXISTING_ADMIN", 2, "Wrong package count"));
            Assert.Null(await new WarehouseInspectionService(db).ReturnAtCounterAsync(declined.MaDonHang, "EXISTING_ADMIN", 1, "SIMULATED customer signed receipt"));
            report.Add(new { Database = name, Counts = counts, Size = size, SeedResult = result, Digest = digest, DemoLogins = loginResults,
                Timeout = new { SqlError = timeout.Number, probe.OrdersBeforeTimeout, QueryTag = "SDMS.DemoSeed.Validate.Orders", RolledBack = true },
                Killed = new { Error = killed.GetType().Name, SqlError = (killed as SqlException)?.Number, probe.KilledSession, RolledBack = true },
                TimeoutStages = timeoutStages, KillStages = killStages, Stages = seedStages,
                Queries = seedCommands.GroupBy(c => c.Tag).Select(g => new { Tag = g.Key, Commands = g.Count(), MaxColumns = g.Max(c => c.Columns),
                    MaxDurationMs = g.Max(c => c.DurationMs), Sql = g.First().Sql }).ToArray(),
                WriteCommands = new { Count = probe.WriteCommandCount, TotalMs = Math.Round(probe.WriteTotalMs, 1), MaxMs = Math.Round(probe.WriteMaxMs, 1),
                    MaxParams = probe.WriteMaxParams, ByTable = probe.WriteByTable.Select(kv => new { Table = kv.Key, Commands = kv.Value.Count,
                        TotalMs = Math.Round(kv.Value.Ms, 1), MaxMs = Math.Round(kv.Value.MaxMs, 1), MaxParams = kv.Value.MaxParams }).OrderByDescending(x => x.TotalMs).ToArray() },
                Checks = "PASS: preservation, rollback, repeat, conflict, business scenarios, constraints, demo login cookies and roles", Cleaned = true });
        }
        finally
        {
            SqlConnection.ClearAllPools();
            if (created)
            {
                await using var drop = master.CreateCommand();
                drop.CommandText = $"DROP DATABASE [{name}];";
                await drop.ExecuteNonQueryAsync();
                output.WriteLine("Cleaned dedicated database: " + name);
            }
        }
        var reportPath = Environment.GetEnvironmentVariable("SDMS_DEMO_REPORT");
        if (!string.IsNullOrWhiteSpace(reportPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(reportPath))!);
            await File.WriteAllTextAsync(reportPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        }
    }
    private static string AdminFingerprint(ApplicationDbContext db)
    {
        var user = db.Users.AsNoTracking().Single(u => u.Id == "existing-admin");
        var staff = db.NhanViens.AsNoTracking().Single(n => n.UserId == user.Id);
        var membership = db.UserRoles.AsNoTracking().Where(r => r.UserId == user.Id).OrderBy(r => r.RoleId).ToArray();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { user, staff = new {
            staff.MaNhanVien, staff.UserId, staff.HoTen, staff.ChucVu, staff.NgaySinh, staff.TrangThaiLamViec }, membership }))));
    }

    private static async Task<string> DigestAsync(ApplicationDbContext db)
    {
        var rows = await db.DonHangs.AsNoTracking().OrderBy(o => o.MaDonHang).Select(o => new { o.MaDonHang, o.MaKhachHang,
            o.TrangThaiDonHang, o.ThoiGianTao, o.PhiGiaoHang, o.SoTienCOD, o.ProvinceCode, o.WardCode }).ToListAsync();
        var stock = await db.TonKhos.AsNoTracking().OrderBy(t => t.MaKhoHang).ThenBy(t => t.MaDonHang)
            .Select(t => new { t.MaKhoHang, t.MaDonHang, t.SoLuongKienHang, t.TrangThai, t.ThoiGianCapNhat }).ToListAsync();
        var journeys = await db.HanhTrinhDonHangs.AsNoTracking().OrderBy(j => j.MaHanhTrinh).Select(j => new {
            j.MaHanhTrinh, j.MaNhanVien, j.MaDotGiaoHang, j.TrangThai, j.ThoiGianTiepNhan, j.ThoiGianHoanThanh, j.MaXuatKhoNguon }).ToListAsync();
        var documents = await db.CodDocuments.AsNoTracking().OrderBy(d => d.Id).Select(d => new {
            d.Id, d.RequestId, d.Kind, d.Status, d.CreatedAt, d.ConfirmedAt, d.CreatedBy }).ToListAsync();
        var entries = await db.CodEntries.AsNoTracking().OrderBy(e => e.DocumentId).ThenBy(e => e.PaymentId)
            .Select(e => new { e.DocumentId, e.PaymentId, e.Amount, e.Actual, e.Revision }).ToListAsync();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { rows, stock, journeys, documents, entries }))));
    }

    private static async Task CheckScenariosAsync(ApplicationDbContext db, DemoSeedOptions options)
    {
        var orders = await db.DonHangs.Include(o => o.TonKhos).Include(o => o.HanhTrinhDonHangs).ToListAsync();
        Assert.Equal(12, orders.Select(o => o.ThoiGianTao.ToString("yyyy-MM", CultureInfo.InvariantCulture)).Distinct().Count());
        Assert.All(orders, o => Assert.True(o.ThoiGianTao >= options.Snapshot.Date.AddMonths(-12) && o.ThoiGianTao <= options.Snapshot));
        foreach (var state in new[] { OrderStateMachine.MoiTao, OrderStateMachine.DaNhapKho, WarehouseRules.Held, WarehouseRules.Refused,
            WarehouseRules.AwaitingSender, WarehouseRules.Returned, OrderStateMachine.DaPhanCong, OrderStateMachine.ChoShipperNhan,
            OrderStateMachine.ChoXuatPhat, OrderStateMachine.DangGiaoHang, OrderStateMachine.GiaoThanhCong, OrderStateMachine.GiaoThatBai,
            DeliveryTaskKind.Returning, DeliveryTaskKind.Returned, DeliveryTaskKind.ReturnFailed, DeliveryTaskKind.AwaitingSenderReturn,
            OrderStateMachine.DangChuyenKho, OrderStateMachine.SuCoChuyenKho })
            Assert.Contains(orders, o => o.TrangThaiDonHang == state);
        foreach (var fee in new[] { WarehouseRules.AwaitingInspection, WarehouseRules.AwaitingApproval, WarehouseRules.Accepted, WarehouseRules.Declined, WarehouseRules.NotRequired })
            Assert.Contains(orders, o => o.TrangThaiXacNhanPhi == fee);
        Assert.Contains(orders, o => o.SoLanGiaoKhach == 2);
        Assert.Contains(orders, o => o.PhiChinhThuc < o.PhiTamTinh && o.TrangThaiXacNhanPhi == WarehouseRules.NotRequired);
        var stocks = orders.SelectMany(o => o.TonKhos).ToList();
        var warehouses = await db.KhoHangs.ToListAsync();
        var loads = warehouses.Select(w => (Count: stocks.Where(t => t.MaKhoHang == w.MaKhoHang && t.TrangThai is "Trong kho" or WarehouseRules.HoldStock).Sum(t => t.SoLuongKienHang), w.SucChuaKho)).ToList();
        Assert.Contains(loads, x => x.Count == 0);
        Assert.Contains(loads, x => x.Count > 0 && x.Count <= x.SucChuaKho * 0.5m);
        Assert.Contains(loads, x => x.Count >= x.SucChuaKho * 0.85m && x.Count < x.SucChuaKho * 0.95m);
        Assert.Contains(loads, x => x.Count == x.SucChuaKho);
        Assert.Contains(loads, x => x.Count >= x.SucChuaKho * 0.95m && x.Count < x.SucChuaKho);
        var inspections = await db.GoodsInspections.ToListAsync();
        foreach (var classification in WarehouseRules.Classifications.Keys) Assert.Contains(inspections, i => i.MaPhanLoaiHang == classification);
        var exports = await db.XuatKhos.ToListAsync();
        var imports = await db.NhapKhos.ToListAsync();
        var handovers = await db.TaskHandovers.ToListAsync();
        foreach (var order in orders)
        {
            foreach (var journey in order.HanhTrinhDonHangs)
            {
                Assert.True(journey.ThoiGianTiepNhan >= order.ThoiGianTao);
                if (journey.MaXuatKhoNguon != null)
                    Assert.Contains(exports, x => x.MaDonHang == journey.MaDonHang && x.MaXuatKho == journey.MaXuatKhoNguon);
                else Assert.True(journey.TrangThai is DeliveryJourneyState.WaitingForExport or DeliveryJourneyState.Withdrawn);
                if (journey.TrangThaiXuLyThatBai == FailedDeliveryResolutionState.Returned)
                {
                    var handover = Assert.Single(handovers, h => h.MaHanhTrinhNguon == journey.MaHanhTrinh);
                    Assert.Contains(imports, n => n.MaBanGiaoNhiemVu == handover.MaBanGiao);
                }
                if (journey.TrangThai is DeliveryJourneyState.Succeeded or DeliveryTaskKind.Returned)
                    Assert.Equal("/images/demo-proof.png", journey.HinhAnhThucTe);
            }
        }
        Assert.Contains(orders, o => o.SoLanGiaoKhach == 3 && o.TrangThaiDonHang == DeliveryTaskKind.AwaitingSenderReturn);
        Assert.Contains(handovers, h => h.Loai == TaskHandoverState.Field && h.TrangThai == TaskHandoverState.Completed && h.MaHanhTrinhMoi != null);
        Assert.Contains(orders.SelectMany(o => o.HanhTrinhDonHangs), h => h.TrangThai == DeliveryJourneyState.Withdrawn);
        Assert.Contains(orders.SelectMany(o => o.HanhTrinhDonHangs), h => h.LyDoTuChoiNhan != null);
        var discrepancies = await db.SaiLechBanGiaos.ToListAsync();
        foreach (var stage in new[] { TransferDiscrepancyStage.Pickup, TransferDiscrepancyStage.Handover, TransferDiscrepancyStage.DestinationReceipt })
            Assert.Contains(discrepancies, d => d.GiaiDoan == stage);
        Assert.Contains(discrepancies, d => d.TrangThai == WarehouseTransferWorkflow.Pending);
        Assert.Contains(discrepancies, d => d.TrangThai == WarehouseTransferWorkflow.Resolved);
        Assert.All(discrepancies, d => Assert.Equal(d.SoKienThucNhan - d.SoKienDuKien, d.ChenhLech));
        var accounts = await new CodLedgerService(db).Accounts().ToListAsync();
        var balances = accounts.Select(CodLedgerService.Balance).ToList();
        Assert.Contains(balances, b => b.Reserved > 0);
        Assert.Contains(balances, b => b.Held > 0 && b.Received > 0 && b.HasCashPlan);
        Assert.Contains(balances, b => b.Reconciled && b.Payable > 0 && b.Paid == 0);
        Assert.Contains(balances, b => b.Paid > 0 && b.Payable > 0);
        Assert.Contains(balances, b => b.Reconciled && b.Paid == b.Expected);
        var kinds = (await db.CodDocuments.ToListAsync()).Select(d => d.Kind).Distinct().ToList();
        foreach (var kind in new[] { "Remittance", "VerifyLegacy", "AdjustCollection", "AdjustReceipt", "Reconcile", "Payout", "CashPlan" }) Assert.Contains(kind, kinds);
        var shifts = await db.PhanCongCas.Include(s => s.CaLamViec).ToListAsync();
        Assert.All(shifts, s => Assert.NotNull(s.GioVaoThucTe));
        Assert.Contains(shifts, s => s.TrangThai == ShiftAssignmentState.Closed);
        Assert.Contains(shifts, s => s.TrangThai == ShiftAssignmentState.CheckedOut);
        Assert.All(shifts.Where(s => s.TrangThai == ShiftAssignmentState.Closed), s =>
        {
            Assert.NotNull(s.ThoiGianChot);
            Assert.NotNull(s.GioRaThucTe);
            Assert.NotNull(s.CodDangGiuLucChot);
        });
    }

    private sealed record QueryMetric(string Tag, string Sql, int Columns, int TimeoutSeconds, double DurationMs);

    private enum SeederFault { None, XactAbortTimeout, KillSession }

    private sealed class SeederQueryProbe : DbCommandInterceptor
    {
        public SeederFault Fault { get; set; }
        public string KillerConnectionString { get; init; } = "";
        public int OrdersBeforeTimeout { get; private set; }
        public short KilledSession { get; private set; }
        public List<QueryMetric> Commands { get; } = [];
        public int WriteCommandCount { get; private set; }
        public double WriteTotalMs { get; private set; }
        public double WriteMaxMs { get; private set; }
        public int WriteMaxParams { get; private set; }
        public Dictionary<string, (int Count, double Ms, double MaxMs, int MaxParams)> WriteByTable { get; } = new(StringComparer.Ordinal);

        public void ResetWrites()
        {
            WriteCommandCount = 0; WriteTotalMs = 0; WriteMaxMs = 0; WriteMaxParams = 0;
            WriteByTable.Clear();
        }

        private void RecordWrite(DbCommand command, double ms)
        {
            var sql = command.CommandText;
            if (!sql.Contains("INSERT INTO", StringComparison.Ordinal) && !sql.Contains("MERGE INTO", StringComparison.Ordinal)
                && !sql.Contains("UPDATE [", StringComparison.Ordinal)) return;
            var table = "other";
            foreach (var kw in new[] { "INSERT INTO [", "MERGE INTO [", "UPDATE [" })
            {
                var idx = sql.IndexOf(kw, StringComparison.Ordinal);
                if (idx >= 0)
                {
                    var start = idx + kw.Length;
                    var end = sql.IndexOf(']', start);
                    if (end > start) { table = sql[start..end]; break; }
                }
            }
            WriteCommandCount++;
            WriteTotalMs += ms;
            if (ms > WriteMaxMs) WriteMaxMs = ms;
            var p = command.Parameters.Count;
            if (p > WriteMaxParams) WriteMaxParams = p;
            var cur = WriteByTable.GetValueOrDefault(table);
            WriteByTable[table] = (cur.Count + 1, cur.Ms + ms, Math.Max(cur.MaxMs, ms), Math.Max(cur.MaxParams, p));
        }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (Fault != SeederFault.None && command.CommandText.StartsWith("-- SDMS.DemoSeed.Validate.Orders", StringComparison.Ordinal))
            {
                var fault = Fault;
                Fault = SeederFault.None;
                await using var count = command.Connection!.CreateCommand();
                count.Transaction = command.Transaction;
                count.CommandText = "SELECT COUNT(*) FROM DonHang;";
                OrdersBeforeTimeout = Convert.ToInt32(await count.ExecuteScalarAsync(cancellationToken));
                if (fault == SeederFault.XactAbortTimeout)
                {
                    command.CommandTimeout = 1;
                    command.CommandText = "SET XACT_ABORT ON;\nWAITFOR DELAY '00:00:03';\n" + command.CommandText;
                }
                else
                {
                    count.CommandText = "SELECT @@SPID;";
                    KilledSession = Convert.ToInt16(await count.ExecuteScalarAsync(cancellationToken));
                    await using var killer = new SqlConnection(KillerConnectionString);
                    await killer.OpenAsync(cancellationToken);
                    await using var kill = killer.CreateCommand();
                    kill.CommandText = $"KILL {KilledSession};";
                    await kill.ExecuteNonQueryAsync(cancellationToken);
                }
            }
            return result;
        }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
            DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.StartsWith("-- SDMS.DemoSeed.Validate.", StringComparison.Ordinal))
                Commands.Add(new QueryMetric(command.CommandText.Split('\n')[0].Trim().TrimStart('-', ' '), command.CommandText,
                    result.FieldCount, command.CommandTimeout, eventData.Duration.TotalMilliseconds));
            else
                RecordWrite(command, eventData.Duration.TotalMilliseconds);
            return ValueTask.FromResult(result);
        }

        public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
            int result, CancellationToken cancellationToken = default)
        {
            RecordWrite(command, eventData.Duration.TotalMilliseconds);
            return ValueTask.FromResult(result);
        }
    }

    private sealed class RejectSixthUser : IUserValidator<ApplicationUser>
    {
        public Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user) => Task.FromResult(
            user.Id == "DMONV06" ? IdentityResult.Failed(new IdentityError { Code = "InjectedFailure", Description = "Rollback test" }) : IdentityResult.Success);
    }

}
