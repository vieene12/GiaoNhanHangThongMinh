#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using SDMS.Controllers;
using SDMS.Data;
using SDMS.Data.Migrations;
using SDMS.Models;
using SDMS.Services;
using Xunit;
using Xunit.Abstractions;

namespace SDMS.Tests;

public sealed class LocalSqlServerFactAttribute : FactAttribute
{
    public static void RecordDatabase(string name)
    {
        var manifest = Environment.GetEnvironmentVariable("SDMS_SQL_TEST_CREATED_DATABASES");
        if (string.IsNullOrEmpty(manifest)) return;
        lock (typeof(LocalSqlServerFactAttribute)) System.IO.File.AppendAllLines(manifest, new[] { name });
    }

    public LocalSqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SDMS_SQL_TEST_SERVER")))
            Skip = "Set SDMS_SQL_TEST_SERVER to a local SQL Server instance; creates a dedicated test database and never drops databases.";
    }
}

public class Phase1SqlServerTests(ITestOutputHelper output)
{
    private sealed class TempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private static T As<T>(T controller, string userId, string role) where T : Controller
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId), new Claim(ClaimTypes.Role, role)
        }, "Test")) };
        controller.ControllerContext = new ControllerContext { HttpContext = http };
        controller.TempData = new TempDataDictionary(http, new TempData());
        return controller;
    }

    [LocalSqlServerFact]
    public async Task Migration_and_handover_preserve_history_and_prevent_unauthorized_or_duplicate_operations()
    {
        var server = Environment.GetEnvironmentVariable("SDMS_SQL_TEST_SERVER")!;
        Assert.Contains(server, new[] { @".\SQLEXPRESS", @"localhost\SQLEXPRESS", "localhost", "127.0.0.1" });
        var database = "SDMS_Phase1_Test_" + Guid.NewGuid().ToString("N")[..12];
        var connection = new SqlConnectionStringBuilder
            { DataSource = server, InitialCatalog = "master", IntegratedSecurity = true, TrustServerCertificate = true };
        await using (var master = new SqlConnection(connection.ConnectionString))
        {
            await master.OpenAsync();
            await using var create = master.CreateCommand();
            create.CommandText = $"CREATE DATABASE [{database}]";
            await create.ExecuteNonQueryAsync();
            LocalSqlServerFactAttribute.RecordDatabase(database);
        }
        connection.InitialCatalog = database;
        output.WriteLine("Dedicated database retained for inspection: " + database);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection.ConnectionString).Options;
        ApplicationDbContext Open() => new(options);
        const string adminId = "ADMIN_TEST";
        const string adminUser = "admin-test-user";
        const string legacyId = "LEGACY_TEST";
        const string legacyUser = "legacy-test-user";

        await using (var db = Open())
        {
            await db.GetService<IMigrator>().MigrateAsync("20261203092534_AddTransferStageDiscrepancies");
            db.Users.AddRange(new ApplicationUser { Id = adminUser, UserName = adminUser, NormalizedUserName = adminUser.ToUpperInvariant(), FullName = "Test Admin", SecurityStamp = "admin-old" },
                new ApplicationUser { Id = legacyUser, UserName = legacyUser, NormalizedUserName = legacyUser.ToUpperInvariant(), FullName = "Test Legacy", SecurityStamp = "legacy-old" });
            db.Roles.Add(new IdentityRole { Id = "TEST_ADMIN_ROLE", Name = RoleNames.Admin, NormalizedName = "ADMIN" });
            await db.SaveChangesAsync();
            var warehouseRole = await db.Roles.SingleAsync(r => r.NormalizedName == "WAREHOUSESHIPPER");
            var interRole = await db.Roles.SingleAsync(r => r.NormalizedName == "INTERWAREHOUSESHIPPER");
            db.UserRoles.AddRange(new IdentityUserRole<string> { UserId = adminUser, RoleId = "TEST_ADMIN_ROLE" },
                new IdentityUserRole<string> { UserId = legacyUser, RoleId = warehouseRole.Id },
                new IdentityUserRole<string> { UserId = legacyUser, RoleId = interRole.Id });
            db.RoleClaims.Add(new IdentityRoleClaim<string> { RoleId = warehouseRole.Id, ClaimType = "permission", ClaimValue = "warehouse-write-legacy" });
            db.NhanViens.AddRange(new NhanVien { MaNhanVien = adminId, UserId = adminUser, HoTen = "Test Admin", ChucVu = RoleNames.Admin, NgaySinh = new DateTime(1990, 1, 1), TrangThaiLamViec = "Đang làm việc" },
                new NhanVien { MaNhanVien = legacyId, UserId = legacyUser, HoTen = "Test Legacy", ChucVu = "WarehouseShipper", NgaySinh = new DateTime(1990, 1, 1), TrangThaiLamViec = "Đang làm việc" });
            db.KhachHangs.Add(new KhachHang { MaKhachHang = "CUSTOMER_TEST", HoTen = "Test Customer", SoDienThoai = "0900000001" });
            db.KhoHangs.AddRange(new KhoHang { MaKhoHang = "K1", TenKho = "Test source", TrangThai = "Hoạt động" }, new KhoHang { MaKhoHang = "K2", TenKho = "Test destination", TrangThai = "Hoạt động" });
            db.CaLamViecs.Add(new CaLamViec { MaCa = "CA_TEST", TenCa = "Test shift", GioBatDau = DateTime.Today, GioKetThuc = DateTime.Today.AddDays(1).AddSeconds(-1) });

            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO PhanCongCa (MaPhanCongCa,MaCa,MaNhanVien,NgayLam,TrangThai,GioVaoThucTe) VALUES (N'PC_LEGACY',N'CA_TEST',{legacyId},{DateTime.Today},{ShiftAssignmentState.Scheduled},{DateTime.Now})");
            // Seed only historical columns before the phase 2 schema exists.
            foreach (var order in new[] { Order("OLD_WAIT", OrderStateMachine.DaPhanCong), Order("OLD_RECEIVED", OrderStateMachine.ChoXuatPhat) })
                await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,DiaChiNguoiNhan,AddressDetail,TongKhoiLuong,PhiGiaoHang,SoTienCOD,TrangThaiDonHang,ThoiGianTao) VALUES ({order.MaDonHang},{order.MaKhachHang},{order.TenNguoiNhan},{order.SoDienThoaiNguoiNhan},{order.DiaChiNguoiNhan},{order.AddressDetail},{order.TongKhoiLuong},{order.PhiGiaoHang},{order.SoTienCOD},{order.TrangThaiDonHang},{order.ThoiGianTao})");
            db.TonKhos.AddRange(Stock("OLD_WAIT", "Trong kho"), Stock("OLD_RECEIVED", "Đã xuất"));
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO [DotGiaoHang] ([MaDotGiaoHang],[MaPhanCongCa],[SoThuTu],[TrangThai],[ThoiGianMo])
                    VALUES (N'B_LEGACY',N'PC_LEGACY',1,N'Đang nhận đơn',GETDATE());
                INSERT INTO [HanhTrinhDonHang] ([MaHanhTrinh],[MaDonHang],[MaNhanVien],[MaDotGiaoHang],[ThoiGianTiepNhan],[TrangThai])
                    VALUES (N'H_OLD_WAIT',N'OLD_WAIT',N'LEGACY_TEST',N'B_LEGACY',GETDATE(),N'Chờ shipper lấy hàng'),
                           (N'H_OLD_RECEIVED',N'OLD_RECEIVED',N'LEGACY_TEST',N'B_LEGACY',GETDATE(),N'Đã nhận hàng');
                """);
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO XuatKho (MaXuatKho,MaDonHang,MaKhoHang,MaNhanVien,MaHanhTrinh,SoLuongKienHang,ThoiGianXuat,TrangThai) VALUES (N'X_OLD',N'OLD_RECEIVED',N'K1',{legacyId},N'H_OLD_RECEIVED',2,{DateTime.Now},N'Đã xuất kho')");
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO ThanhToan (MaThanhToan,MaDonHang,MaShipper,SoTienThanhToan,PhuongThucThanhToan,ThoiGianThanhToan,TrangThaiThanhToan) VALUES (N'COD_OLD',N'OLD_RECEIVED',{legacyId},50000,N'COD',GETDATE(),{CodPaymentState.Collected})");
            await db.SaveChangesAsync();
        }

        await using (var db = Open())
        {
            await db.Database.MigrateAsync();
            Assert.Equal(new[] { "ADMIN", "CUSTOMER", "SHIPPER" }, await db.Roles.OrderBy(r => r.NormalizedName).Select(r => r.NormalizedName).ToArrayAsync());
            Assert.Equal(1, await db.UserRoles.CountAsync(r => r.UserId == legacyUser));
            Assert.Equal(RoleNames.Shipper, (await db.NhanViens.FindAsync(legacyId))!.ChucVu);
            Assert.Equal(RoleNames.Admin, (await db.NhanViens.FindAsync(adminId))!.ChucVu);
            Assert.NotEqual("legacy-old", (await db.Users.FindAsync(legacyUser))!.SecurityStamp);
            Assert.Equal(2, await db.DonHangs.CountAsync());
            Assert.Equal(2, await db.HanhTrinhDonHangs.CountAsync());
            Assert.Equal(2, await db.TonKhos.CountAsync());
            Assert.Equal(50000, (await db.ThanhToans.FindAsync("COD_OLD"))!.SoTienThanhToan);
            Assert.Equal(legacyId, (await db.XuatKhos.FindAsync("X_OLD"))!.MaNhanVien);
            Assert.Equal(DeliveryJourneyState.WaitingForExport, (await db.HanhTrinhDonHangs.FindAsync("H_OLD_WAIT"))!.TrangThai);
            Assert.Null((await db.HanhTrinhDonHangs.FindAsync("H_OLD_RECEIVED"))!.SoKienThucNhan);
            Assert.True(await db.RoleMigrationArchives.AnyAsync(r => r.LoaiDuLieu == "RoleClaim"));
            Assert.False(await db.RoleClaims.AnyAsync());
            var service = new DeliveryHandoverService(db, new DeliveryShiftService(db));
            Assert.Null(await service.VerifyLegacyCountAsync("H_OLD_RECEIVED", adminId, 2));
        }

        var scenario = await NewScenarioAsync(Open);
        await using (var db = Open())
        {
            var service = new DeliveryHandoverService(db, new DeliveryShiftService(db));
            Assert.NotNull(await service.ReceiveAsync(scenario.Journey, scenario.Employee, 2));
            Assert.NotNull(await service.ExportAsync(scenario.Journey, legacyId));
            Assert.Null(await service.ExportAsync(scenario.Journey, adminId));
            Assert.Null(await service.ExportAsync(scenario.Journey, adminId));
        }
        await using (var db = Open())
        {
            var service = new DeliveryHandoverService(db, new DeliveryShiftService(db));
            Assert.NotNull(await service.ReceiveAsync(scenario.Journey, legacyId, 2));
            Assert.NotNull(await service.ReceiveAsync(scenario.Journey, scenario.Employee, 1));
            Assert.Null(await service.ReceiveAsync(scenario.Journey, scenario.Employee, 2));
            Assert.Null(await service.ReceiveAsync(scenario.Journey, scenario.Employee, 2));
            Assert.Single(await db.XuatKhos.Where(x => x.MaHanhTrinh == scenario.Journey).ToListAsync());
            Assert.Equal(adminId, (await db.XuatKhos.SingleAsync(x => x.MaHanhTrinh == scenario.Journey)).MaNhanVien);
            Assert.Equal(2, (await db.HanhTrinhDonHangs.FindAsync(scenario.Journey))!.SoKienThucNhan);
            Assert.Equal(OrderStateMachine.ChoXuatPhat, (await db.DonHangs.FindAsync(scenario.Order))!.TrangThaiDonHang);
            Assert.Single(await db.NhatKyHeThongs.Where(n => n.HanhDong == "Shipper xác nhận nhận hàng" && n.MaNhanVien == scenario.Employee).ToListAsync());
        }

        for (var race = 0; race < 3; race++)
        {
            var concurrent = await NewScenarioAsync(Open);
            async Task<string?> ExportOnce()
            {
                await using var db = Open();
                return await new DeliveryHandoverService(db, new DeliveryShiftService(db)).ExportAsync(concurrent.Journey, adminId);
            }
            var exports = await Task.WhenAll(ExportOnce(), ExportOnce());
            Assert.Contains(exports, e => e == null);
            await using (var db = Open()) Assert.Equal(1, await db.XuatKhos.CountAsync(x => x.MaHanhTrinh == concurrent.Journey));
            async Task<string?> ReceiveOrRecall(bool receive)
            {
                await using var db = Open();
                var service = new DeliveryHandoverService(db, new DeliveryShiftService(db));
                return receive ? await service.ReceiveAsync(concurrent.Journey, concurrent.Employee, 2)
                    : await service.RecallAsync(concurrent.Journey, adminId, 2);
            }
            var outcomes = await Task.WhenAll(ReceiveOrRecall(true), ReceiveOrRecall(false));
            Assert.Equal(1, outcomes.Count(e => e == null));
            await using (var db = Open())
            {
                var journey = await db.HanhTrinhDonHangs.FindAsync(concurrent.Journey);
                var stock = await db.TonKhos.SingleAsync(t => t.MaDonHang == concurrent.Order);
                Assert.Equal(journey!.TrangThai == DeliveryJourneyState.Received ? "Đã xuất" : "Trong kho", stock.TrangThai);
            }
        }

        var recalled = await NewScenarioAsync(Open);
        await using (var db = Open())
        {
            var service = new DeliveryHandoverService(db, new DeliveryShiftService(db));
            Assert.Null(await service.ExportAsync(recalled.Journey, adminId));
            Assert.Null(await service.RecallAsync(recalled.Journey, adminId, 2));
            Assert.Null(await service.RecallAsync(recalled.Journey, adminId, 2));
            Assert.Equal(1, await db.XuatKhos.CountAsync(x => x.MaHanhTrinh == recalled.Journey));
            Assert.Equal(1, await db.NhapKhos.CountAsync(n => n.MaHanhTrinhThuHoi == recalled.Journey));
            Assert.Equal(OrderStateMachine.DaNhapKho, (await db.DonHangs.FindAsync(recalled.Order))!.TrangThaiDonHang);
            var controller = As(new AdminController(db, null!, new DeliveryShiftService(db), OperationalTestFactory.Operations(db)), adminUser, RoleNames.Admin);
            Assert.IsType<RedirectToActionResult>(await controller.AssignDelivery(recalled.Order, recalled.Employee, recalled.Route));
            Assert.NotNull(controller.TempData["Success"]);
        }

        var refusedPickup = await NewScenarioAsync(Open);
        await using (var db = Open())
        {
            var service = new DeliveryHandoverService(db, new DeliveryShiftService(db));
            Assert.Null(await service.ExportAsync(refusedPickup.Journey, adminId));
            Assert.NotNull(await service.RefusePickupAsync(refusedPickup.Journey, legacyId, 1, "Missing parcel"));
            Assert.Null(await service.RefusePickupAsync(refusedPickup.Journey, refusedPickup.Employee, 1, "Missing parcel"));
            Assert.Null(await service.RefusePickupAsync(refusedPickup.Journey, refusedPickup.Employee, 1, "Missing parcel"));
            Assert.NotNull(await service.ReceiveAsync(refusedPickup.Journey, refusedPickup.Employee, 2));
            Assert.Null((await db.HanhTrinhDonHangs.FindAsync(refusedPickup.Journey))!.ThoiGianNhanHang);
            Assert.Null(await service.RecallAsync(refusedPickup.Journey, adminId, 1));
            Assert.Equal(WarehouseRules.Held, (await db.DonHangs.FindAsync(refusedPickup.Order))!.TrangThaiDonHang);
            Assert.Equal(WarehouseRules.HoldStock, (await db.TonKhos.SingleAsync(t => t.MaDonHang == refusedPickup.Order)).TrangThai);
            Assert.Equal(2, (await db.XuatKhos.SingleAsync(x => x.MaHanhTrinh == refusedPickup.Journey)).SoLuongKienHang);
            Assert.Equal(1, (await db.NhapKhos.SingleAsync(x => x.MaHanhTrinhThuHoi == refusedPickup.Journey)).SoLuongKienHang);
        }

        // Unknown or short counts cannot complete delivery or create COD.
        var delivery = await NewScenarioAsync(Open);
        await using (var db = Open())
        {
            var service = new DeliveryHandoverService(db, new DeliveryShiftService(db));
            Assert.Null(await service.ExportAsync(delivery.Journey, adminId));
            Assert.Null(await service.ReceiveAsync(delivery.Journey, delivery.Employee, 2));
            var journey = (await db.HanhTrinhDonHangs.Include(h => h.DotGiaoHang).SingleAsync(h => h.MaHanhTrinh == delivery.Journey));
            journey.TrangThai = DeliveryJourneyState.Delivering;
            journey.DotGiaoHang!.TrangThai = DeliveryBatchState.Delivering;
            (await db.DonHangs.FindAsync(delivery.Order))!.TrangThaiDonHang = OrderStateMachine.DangGiaoHang;
            await db.SaveChangesAsync();
        }
        foreach (int? actual in new int?[] { null, 1, 2 })
        {
            await using var db = Open();
            var journey = (await db.HanhTrinhDonHangs.FindAsync(delivery.Journey))!;
            journey.SoKienThucNhan = actual;
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            var controller = As(new ShipperController(db, OperationalTestFactory.Environment(), new DeliveryShiftService(db),
                new DeliveryHandoverService(db, new DeliveryShiftService(db)), OperationalTestFactory.Operations(db)), delivery.User, RoleNames.Shipper);
            if (actual == 2)
            {
                db.LenhChuyenKhos.Add(new LenhChuyenKho { MaLenhChuyen = "L" + delivery.Order, MaDonHang = delivery.Order,
                    MaKhoNguon = "K1", MaKhoDich = "K2", MaShipperLienKho = delivery.Employee,
                    MaNguoiTao = adminId, SoThuTuChang = 1, TrangThai = WarehouseTransferState.Completed });
                var discrepancy = new SaiLechBanGiao { MaSaiLech = "D" + delivery.Order, MaLenhChuyen = "L" + delivery.Order,
                    SoKienDuKien = 3, SoKienThucNhan = 2, ChenhLech = -1, LoaiSaiLech = "Shortage" };
                db.SaiLechBanGiaos.Add(discrepancy);
                await db.SaveChangesAsync();
                await controller.ConfirmDelivery(delivery.Journey, true, "", "", OperationalTestFactory.Proof(), "Test recipient",50000m);
                Assert.NotNull(controller.TempData["ErrorMessage"]);
                Assert.False(await db.ThanhToans.AnyAsync(t => t.MaDonHang == delivery.Order));
                discrepancy.TrangThai = WarehouseTransferWorkflow.Resolved;
                await db.SaveChangesAsync();
                await controller.ConfirmDelivery(delivery.Journey, true, "", "", OperationalTestFactory.Proof(), "Test recipient",50000m);
                Assert.False(await db.ThanhToans.AnyAsync(t => t.MaDonHang == delivery.Order));
                discrepancy.MaNguoiXuLy = adminId;
                discrepancy.ThoiGianXuLy = DateTime.Now;
                discrepancy.HuongXuLy = "Test: verified shortage exception";
                await db.SaveChangesAsync();
                db.ChangeTracker.Clear();
            }
            await controller.ConfirmDelivery(delivery.Journey, true, "", "", OperationalTestFactory.Proof(), "Test recipient",50000m);
            db.ChangeTracker.Clear();
            Assert.Equal(actual == 2 ? DeliveryJourneyState.Succeeded : DeliveryJourneyState.Delivering,
                (await db.HanhTrinhDonHangs.FindAsync(delivery.Journey))!.TrangThai);
            Assert.Equal(actual == 2 ? 1 : 0, await db.ThanhToans.CountAsync(t => t.MaDonHang == delivery.Order));
        }

        // Phase 4: actual cash is mandatory and independent from the expected amount.
        foreach(var amounts in new[]{(Expected:0m,Actual:0m),(Expected:50000m,Actual:40000m),(Expected:50000m,Actual:60000m),(Expected:50000m,Actual:0m)})
        {
            var cash=await NewScenarioAsync(Open);
            await using var db=Open();
            var service=new DeliveryHandoverService(db,new DeliveryShiftService(db));
            Assert.Null(await service.ExportAsync(cash.Journey,adminId));Assert.Null(await service.ReceiveAsync(cash.Journey,cash.Employee,2));
            var journey=await db.HanhTrinhDonHangs.Include(h=>h.DotGiaoHang).SingleAsync(h=>h.MaHanhTrinh==cash.Journey);
            journey.TrangThai=DeliveryJourneyState.Delivering;journey.DotGiaoHang!.TrangThai=DeliveryBatchState.Delivering;
            var order=(await db.DonHangs.FindAsync(cash.Order))!;order.TrangThaiDonHang=OrderStateMachine.DangGiaoHang;order.SoTienCOD=amounts.Expected;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var controller=As(new ShipperController(db,OperationalTestFactory.Environment(),new DeliveryShiftService(db),new DeliveryHandoverService(db,new DeliveryShiftService(db)),OperationalTestFactory.Operations(db)),cash.User,RoleNames.Shipper);
            if(amounts.Expected>0)
            {
                await controller.ConfirmDelivery(cash.Journey,true,"","",OperationalTestFactory.Proof(),"Recipient");
                Assert.False(await db.ThanhToans.AnyAsync(p=>p.MaDonHang==cash.Order));
                Assert.Equal(DeliveryJourneyState.Delivering,(await db.HanhTrinhDonHangs.FindAsync(cash.Journey))!.TrangThai);
            }
            await controller.ConfirmDelivery(cash.Journey,true,"","",OperationalTestFactory.Proof(),"Recipient",amounts.Actual);
            await controller.ConfirmDelivery(cash.Journey,true,"","",OperationalTestFactory.Proof(),"Recipient",amounts.Actual);
            db.ChangeTracker.Clear();Assert.Equal(DeliveryJourneyState.Succeeded,(await db.HanhTrinhDonHangs.FindAsync(cash.Journey))!.TrangThai);
            var cashRows=await db.ThanhToans.Where(p=>p.MaDonHang==cash.Order).ToListAsync();
            if(amounts.Expected==0)Assert.Empty(cashRows);else{var row=Assert.Single(cashRows);Assert.Equal(amounts.Actual,row.CodCollected);Assert.Equal(amounts.Expected,row.CodExpected);}
        }

        // The same role handles transfers, but only its assigned task and active shift.
        var carrier = await NewScenarioAsync(Open);
        await using (var db = Open())
        {
            var journey = (await db.HanhTrinhDonHangs.FindAsync(carrier.Journey))!;
            journey.TrangThai = DeliveryJourneyState.Withdrawn;
            (await db.DonHangs.FindAsync(carrier.Order))!.TrangThaiDonHang = OrderStateMachine.ChoChuyenKho;
            db.LenhChuyenKhos.Add(new LenhChuyenKho { MaLenhChuyen = "L" + carrier.Order, MaDonHang = carrier.Order,
                MaKhoNguon = "K1", MaKhoDich = "K2", MaShipperLienKho = carrier.Employee, MaNguoiTao = adminId, SoThuTuChang = 1 });
            await db.SaveChangesAsync();
            var warehouse = As(new WarehouseController(db, new DeliveryHandoverService(db, new DeliveryShiftService(db)), OperationalTestFactory.Operations(db)), adminUser, RoleNames.Admin);
            await warehouse.ConfirmTransferExport(carrier.Order);
            Assert.Equal(adminId, (await db.XuatKhos.SingleAsync(x => x.MaDonHang == carrier.Order)).MaNhanVien);
        }
        await using (var db = Open())
        {
            var wrongOwner = As(new InterWarehouseController(db), legacyUser, RoleNames.Shipper);
            await wrongOwner.AcceptTransfer(carrier.Order, 2, null);
            Assert.NotNull(wrongOwner.TempData["Error"]);
            var shift = await db.PhanCongCas.SingleAsync(p => p.MaNhanVien == carrier.Employee);
            shift.NgayLam = DateTime.Today.AddDays(-2);
            await db.SaveChangesAsync();
            var owner = As(new InterWarehouseController(db), carrier.User, RoleNames.Shipper);
            await owner.AcceptTransfer(carrier.Order, 2, null);
            Assert.NotNull(owner.TempData["Error"]);
            Assert.Null((await db.LenhChuyenKhos.SingleAsync(l => l.MaDonHang == carrier.Order)).ThoiGianNhanVanChuyen);
            shift.NgayLam = DateTime.Today;
            await db.SaveChangesAsync();
            await owner.AcceptTransfer(carrier.Order, 2, null);
            Assert.NotNull(owner.TempData["Success"]);
            Assert.Equal(WarehouseTransferState.InTransit, (await db.LenhChuyenKhos.SingleAsync(l => l.MaDonHang == carrier.Order)).TrangThai);
            await owner.ConfirmHandover(carrier.Order, 2, null);
            Assert.False(await db.TonKhos.AnyAsync(t => t.MaDonHang == carrier.Order && t.MaKhoHang == "K2"));
        }
        await using (var db = Open())
        {
            var warehouse = As(new WarehouseController(db, new DeliveryHandoverService(db, new DeliveryShiftService(db)), OperationalTestFactory.Operations(db)), adminUser, RoleNames.Admin);
            await warehouse.ConfirmTransferReceipt(carrier.Order, "Test shelf", 2, null);
            Assert.Equal(OrderStateMachine.DaNhapKho, (await db.DonHangs.FindAsync(carrier.Order))!.TrangThaiDonHang);
            Assert.Equal(2, (await db.TonKhos.SingleAsync(t => t.MaDonHang == carrier.Order && t.MaKhoHang == "K2")).SoLuongKienHang);
        }

        // Failure guards execute in a rolled-back fixture transaction; no existing database is touched.
        await using (var db = Open())
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            db.Roles.Add(new IdentityRole { Id = "TEST_LEGACY_CONFLICT", Name = "WarehouseShipper", NormalizedName = "WAREHOUSESHIPPER" });
            await db.SaveChangesAsync();
            db.UserRoles.Add(new IdentityUserRole<string> { UserId = adminUser, RoleId = "TEST_LEGACY_CONFLICT" });
            await db.SaveChangesAsync();
            var sql = new MergeShipperRolesAndSeparateDeliveryHandover().UpOperations.OfType<SqlOperation>().Last().Sql;
            await Assert.ThrowsAsync<SqlException>(() => db.Database.ExecuteSqlRawAsync(sql));
            await transaction.RollbackAsync();
        }
        output.WriteLine("Verified migration archives, three roles, no privilege escalation, legacy records, ownership, counts, idempotency, concurrent export/receive/recall and reassignment.");
    }

    private static DonHang Order(string id, string state) => new()
    {
        MaDonHang = id, MaKhachHang = "CUSTOMER_TEST", TenNguoiNhan = "Test recipient", SoDienThoaiNguoiNhan = "0900000002",
        DiaChiNguoiNhan = "Test address", AddressDetail = "Test address", TrangThaiDonHang = state, SoTienCOD = 50000, PhiGiaoHang = 30000, TongKhoiLuong = 1
    };
    private static TonKho Stock(string id, string state) => new()
        { MaDonHang = id, MaKhoHang = "K1", SoLuongKienHang = 2, KhoiLuongThucTe = 1, ViTriLuuTru = "Test shelf", TrangThai = state };

    private static async Task<(string Order, string Journey, string Employee, string User, string Route)> NewScenarioAsync(Func<ApplicationDbContext> open)
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var orderId = "O" + suffix; var employeeId = "S" + suffix; var userId = "U" + suffix;
        var routeId = "R" + suffix; var assignmentId = "P" + suffix; var batchId = "B" + suffix; var journeyId = "H" + suffix;
        await using var db = open();
        db.Users.Add(new ApplicationUser { Id = userId, UserName = userId, NormalizedUserName = userId.ToUpperInvariant(), FullName = "Test Shipper", SecurityStamp = Guid.NewGuid().ToString() });
        db.NhanViens.Add(new NhanVien { MaNhanVien = employeeId, UserId = userId, HoTen = "Test Shipper", ChucVu = RoleNames.Shipper, NgaySinh = new DateTime(1990, 1, 1), TrangThaiLamViec = "Đang làm việc" });
        db.PhanCongKhos.Add(new PhanCongKho { MaPhanCongKho = "K" + suffix, MaNhanVien = employeeId, MaKhoHang = "K1", NgayBatDau = DateTime.Today.AddDays(-1) });
        db.TuyenGiaos.Add(new TuyenGiao { MaTuyen = routeId, TenTuyen = "Test route", KhuVuc = "Test area" });
        db.PhanCongTuyens.Add(new PhanCongTuyen { MaPhanCongTuyen = "T" + suffix, MaNhanVien = employeeId, MaTuyen = routeId, NgayBatDau = DateTime.Today.AddDays(-1) });
        db.PhanCongCas.Add(new PhanCongCa { MaPhanCongCa = assignmentId, MaCa = "CA_TEST", MaNhanVien = employeeId, NgayLam = DateTime.Today, GioVaoThucTe = DateTime.Now, TrangThai = ShiftAssignmentState.Scheduled });
        db.DotGiaoHangs.Add(new DotGiaoHang { MaDotGiaoHang = batchId, MaPhanCongCa = assignmentId, SoThuTu = 1 });
        db.DonHangs.Add(Order(orderId, OrderStateMachine.DaPhanCong));
        db.TonKhos.Add(Stock(orderId, "Trong kho"));
        db.HanhTrinhDonHangs.Add(new HanhTrinhDonHang { MaHanhTrinh = journeyId, MaDonHang = orderId, MaNhanVien = employeeId,
            MaDotGiaoHang = batchId, MaTuyen = routeId, TrangThai = DeliveryJourneyState.WaitingForExport });
        await db.SaveChangesAsync();
        return (orderId, journeyId, employeeId, userId, routeId);
    }
}
