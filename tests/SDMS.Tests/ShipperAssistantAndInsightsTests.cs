using System;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SDMS.Controllers;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;
using Xunit;

namespace SDMS.Tests;

public sealed class ShipperAssistantAndInsightsTests
{
    private sealed class FixedClock(DateTime now) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(now, DateTimeKind.Utc));
    }

    [Theory]
    [InlineData("Tôi còn bao nhiêu đơn chưa giao?", ShipperAssistantIntent.ActiveDeliveries)]
    [InlineData("toi con bao nhieu don", ShipperAssistantIntent.ActiveDeliveries)]
    [InlineData("Nên giao đơn nào trước?", ShipperAssistantIntent.RoutePriority)]
    [InlineData("lo trinh giao hang uu tien", ShipperAssistantIntent.RoutePriority)]
    [InlineData("Tôi đang giữ bao nhiêu tiền COD?", ShipperAssistantIntent.CodHeld)]
    [InlineData("tien thu ho cod", ShipperAssistantIntent.CodHeld)]
    [InlineData("Ca hôm nay mấy giờ hết?", ShipperAssistantIntent.ShiftSchedule)]
    [InlineData("lich ca lam viec", ShipperAssistantIntent.ShiftSchedule)]
    [InlineData("Có lệnh chuyển kho nào chờ tôi nhận không?", ShipperAssistantIntent.InterWarehouseTransfers)]
    [InlineData("Hiệu suất giao hàng của tôi thế nào?", ShipperAssistantIntent.PersonalPerformance)]
    [InlineData("Xin chào bạn ơi", ShipperAssistantIntent.Unknown)]
    public void DetectIntent_recognizes_vietnamese_with_and_without_diacritics(string question, ShipperAssistantIntent expected)
    {
        var normalized = ShipperRouteAdvisorService.NormalizeKey(question);
        Assert.Equal(expected, ShipperAssistantService.DetectIntent(normalized));
    }

    [LocalSqlServerFact]
    public async Task Shipper_insights_and_assistant_are_accurate_isolated_and_strictly_readonly()
    {
        var server = Environment.GetEnvironmentVariable("SDMS_SQL_TEST_SERVER")!;
        var dbName = "SDMS_ShipAI_" + Guid.NewGuid().ToString("N")[..12];
        var masterCs = new SqlConnectionStringBuilder { DataSource = server, InitialCatalog = "master", IntegratedSecurity = true, TrustServerCertificate = true }.ConnectionString;
        await using (var master = new SqlConnection(masterCs))
        {
            await master.OpenAsync();
            await using var cmd = master.CreateCommand();
            cmd.CommandText = $"CREATE DATABASE [{dbName}];";
            await cmd.ExecuteNonQueryAsync();
            LocalSqlServerFactAttribute.RecordDatabase(dbName);
        }

        try
        {
            var cs = new SqlConnectionStringBuilder(masterCs) { InitialCatalog = dbName }.ConnectionString;
            await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(cs).Options);
            await db.Database.MigrateAsync();

            var now = new DateTime(2026, 12, 18, 14, 0, 0);
            db.Users.AddRange(
                new ApplicationUser { Id = "U_S1", UserName = "s1@test", Email = "s1@test", FullName = "Shipper One" },
                new ApplicationUser { Id = "U_S2", UserName = "s2@test", Email = "s2@test", FullName = "Shipper Two" },
                new ApplicationUser { Id = "U_K1", UserName = "k1@test", Email = "k1@test", FullName = "Khach One" });
            db.NhanViens.AddRange(
                new NhanVien { MaNhanVien = "NV_S1", UserId = "U_S1", HoTen = "Shipper One", ChucVu = RoleNames.Shipper, TrangThaiLamViec = "Đang làm việc", Email = "s1@test", SoDienThoai = "0900000101" },
                new NhanVien { MaNhanVien = "NV_S2", UserId = "U_S2", HoTen = "Shipper Two", ChucVu = RoleNames.Shipper, TrangThaiLamViec = "Đang làm việc", Email = "s2@test", SoDienThoai = "0900000102" });
            db.KhachHangs.Add(new KhachHang { MaKhachHang = "KH_S1", UserId = "U_K1", HoTen = "Khach One", Email = "k1@test", SoDienThoai = "0900000201" });

            db.KhoHangs.AddRange(
                new KhoHang { MaKhoHang = "KHO_A", TenKho = "Kho A", TrangThai = "Hoạt động" },
                new KhoHang { MaKhoHang = "KHO_B", TenKho = "Kho B", TrangThai = "Hoạt động" });

            db.CaLamViecs.Add(new CaLamViec
            {
                MaCa = "CA_1", TenCa = "Ca Chiều",
                GioBatDau = now.Date.AddHours(13), GioKetThuc = now.Date.AddHours(18)
            });
            db.PhanCongCas.Add(new PhanCongCa
            {
                MaPhanCongCa = "PC_1", MaNhanVien = "NV_S1", MaCa = "CA_1",
                NgayLam = now.Date, TrangThai = ShiftAssignmentState.Scheduled,
                GioVaoThucTe = now.Date.AddHours(13)
            });

            // Orders: 2 delivered in 7d (30m & 60m -> avg 45m), 1 failed in 15d, 1 active delivering for NV_S1, 1 active for NV_S2
            db.DonHangs.AddRange(
                new DonHang { MaDonHang = "DH_S1_D1", MaKhachHang = "KH_S1", TenNguoiNhan = "A", SoDienThoaiNguoiNhan = "0911111111", ProvinceCode = "79", ProvinceName = "TP. HCM", DistrictName = "Quận 1", TrangThaiDonHang = OrderStateMachine.GiaoThanhCong, ThoiGianTao = now.AddDays(-2), PhiGiaoHang = 20000 },
                new DonHang { MaDonHang = "DH_S1_D2", MaKhachHang = "KH_S1", TenNguoiNhan = "B", SoDienThoaiNguoiNhan = "0911111112", ProvinceCode = "79", ProvinceName = "TP. HCM", DistrictName = "Quận 1", TrangThaiDonHang = OrderStateMachine.GiaoThanhCong, ThoiGianTao = now.AddDays(-3), PhiGiaoHang = 20000 },
                new DonHang { MaDonHang = "DH_S1_F1", MaKhachHang = "KH_S1", TenNguoiNhan = "C", SoDienThoaiNguoiNhan = "0911111113", ProvinceCode = "79", ProvinceName = "TP. HCM", DistrictName = "Quận 3", TrangThaiDonHang = OrderStateMachine.GiaoThatBai, ThoiGianTao = now.AddDays(-15), SoLanGiaoKhach = 2, PhiGiaoHang = 20000 },
                new DonHang { MaDonHang = "DH_S1_ACT", MaKhachHang = "KH_S1", TenNguoiNhan = "D", SoDienThoaiNguoiNhan = "0911111114", ProvinceCode = "79", ProvinceName = "TP. HCM", DistrictName = "Quận 1", WardName = "Phường Bến Nghé", AddressDetail = "123 Lê Lợi, Q1", SoTienCOD = 1_500_000m, TrangThaiDonHang = OrderStateMachine.DangGiaoHang, ThoiGianTao = now.AddHours(-2), PhiGiaoHang = 20000 },
                new DonHang { MaDonHang = "DH_S2_SECRET", MaKhachHang = "KH_S1", TenNguoiNhan = "Secret", SoDienThoaiNguoiNhan = "0911111115", ProvinceCode = "01", ProvinceName = "Hà Nội", TrangThaiDonHang = OrderStateMachine.DangGiaoHang, ThoiGianTao = now.AddHours(-1), PhiGiaoHang = 20000 });

            db.HanhTrinhDonHangs.AddRange(
                new HanhTrinhDonHang { MaHanhTrinh = "HT_D1", MaDonHang = "DH_S1_D1", MaNhanVien = "NV_S1", TrangThai = DeliveryJourneyState.Succeeded, ThoiGianTiepNhan = now.AddDays(-2), ThoiGianHoanThanh = now.AddDays(-2).AddMinutes(30) },
                new HanhTrinhDonHang { MaHanhTrinh = "HT_D2", MaDonHang = "DH_S1_D2", MaNhanVien = "NV_S1", TrangThai = DeliveryJourneyState.Succeeded, ThoiGianTiepNhan = now.AddDays(-3), ThoiGianHoanThanh = now.AddDays(-3).AddMinutes(60) },
                new HanhTrinhDonHang { MaHanhTrinh = "HT_F1", MaDonHang = "DH_S1_F1", MaNhanVien = "NV_S1", TrangThai = DeliveryJourneyState.Failed, ThoiGianTiepNhan = now.AddDays(-15), ThoiGianHoanThanh = now.AddDays(-15).AddMinutes(20) },
                new HanhTrinhDonHang { MaHanhTrinh = "HT_ACT", MaDonHang = "DH_S1_ACT", MaNhanVien = "NV_S1", TrangThai = "Đang giao", ThoiGianTiepNhan = now.AddHours(-1) },
                new HanhTrinhDonHang { MaHanhTrinh = "HT_S2", MaDonHang = "DH_S2_SECRET", MaNhanVien = "NV_S2", TrangThai = "Đang giao", ThoiGianTiepNhan = now.AddHours(-1) });

            db.ThanhToans.Add(new ThanhToan
            {
                MaThanhToan = "TT_S1_1", MaDonHang = "DH_S1_D1", MaShipper = "NV_S1",
                PhuongThucThanhToan = "COD", TrangThaiThanhToan = "Đã thu hộ",
                CodExpected = 500_000m, CodCollected = 500_000m,
                ThoiGianThanhToan = now.AddDays(-2)
            });

            db.LenhChuyenKhos.Add(new LenhChuyenKho
            {
                MaLenhChuyen = "LCK_S1", MaDonHang = "DH_S1_ACT",
                MaKhoNguon = "KHO_A", MaKhoDich = "KHO_B",
                MaShipperLienKho = "NV_S1",
                MaNguoiTao = "NV_S1",
                SoThuTuChang = 1,
                TrangThai = WarehouseTransferState.WaitingForCarrierPickup,
                ThoiGianTao = now.AddHours(-1)
            });

            await db.SaveChangesAsync();

            var orderCountBefore = await db.DonHangs.CountAsync();
            var journeyCountBefore = await db.HanhTrinhDonHangs.CountAsync();
            var logCountBefore = await db.NhatKyHeThongs.CountAsync();

            var clock = new FixedClock(now);
            var routeAdvisor = new ShipperRouteAdvisorService(db, clock);
            var insightsSvc = new ShipperInsightsService(db, clock);
            var assistantSvc = new ShipperAssistantService(db, routeAdvisor, insightsSvc, clock);

            // 1. Verify Feature 5 (Shipper Self-Insights)
            var insights = await insightsSvc.GetInsightsAsync("NV_S1", "Shipper One");
            Assert.Equal(2, insights.Last7DaysTotal);
            Assert.Equal(2, insights.Last7DaysDelivered);
            Assert.Equal(100.0m, insights.Last7DaysSuccessRate);
            Assert.Equal(3, insights.Last30DaysTotal);
            Assert.Equal(2, insights.Last30DaysDelivered);
            Assert.Equal(1, insights.Last30DaysFailed);
            Assert.Equal(66.7m, insights.Last30DaysSuccessRate);
            Assert.Equal(1, insights.Last30DaysShiftsWorked);
            Assert.Equal(2.0m, insights.AvgDeliveredPerShift);
            Assert.Equal(45.0m, insights.AvgDeliveryMinutes);
            Assert.Equal(500_000m, insights.CodHeldAmount);
            Assert.Equal(1, insights.ActiveDeliveriesCount);
            Assert.Equal(1, insights.ActiveTransfersCount);
            Assert.NotEmpty(insights.TopAreas);
            Assert.Contains(insights.ImprovementTips, t => t.Contains("500"));

            // 2. Verify Feature 4 (Shipper Assistant) across all intents
            var aActive = await assistantSvc.AskAsync("NV_S1", "Shipper One", "Tôi còn bao nhiêu đơn chưa giao?");
            Assert.Equal(ShipperAssistantIntent.ActiveDeliveries, aActive.Intent);
            Assert.Contains("1 đơn hoạt động", aActive.Summary);

            var aRoute = await assistantSvc.AskAsync("NV_S1", "Shipper One", "Nên giao đơn nào trước?");
            Assert.Equal(ShipperAssistantIntent.RoutePriority, aRoute.Intent);
            Assert.Contains(aRoute.Highlights, h => h.Contains("DH_S1_ACT"));

            var aCod = await assistantSvc.AskAsync("NV_S1", "Shipper One", "Tôi đang giữ bao nhiêu tiền COD?");
            Assert.Equal(ShipperAssistantIntent.CodHeld, aCod.Intent);
            Assert.Contains("500", aCod.Summary);

            var aShift = await assistantSvc.AskAsync("NV_S1", "Shipper One", "Ca hôm nay mấy giờ hết?");
            Assert.Equal(ShipperAssistantIntent.ShiftSchedule, aShift.Intent);
            Assert.Contains(aShift.Highlights, h => h.Contains("Ca Chiều"));

            var aTransfer = await assistantSvc.AskAsync("NV_S1", "Shipper One", "Có lệnh chuyển kho nào chờ tôi nhận không?");
            Assert.Equal(ShipperAssistantIntent.InterWarehouseTransfers, aTransfer.Intent);
            Assert.Contains(aTransfer.Highlights, h => h.Contains("LCK_S1"));

            var aPerf = await assistantSvc.AskAsync("NV_S1", "Shipper One", "Hiệu suất giao hàng của tôi thế nào?");
            Assert.Equal(ShipperAssistantIntent.PersonalPerformance, aPerf.Intent);
            Assert.Contains("66.7%", aPerf.Summary);

            // Isolation check: NV_S1 cannot look up NV_S2's order
            var aSecret = await assistantSvc.AskAsync("NV_S1", "Shipper One", "Kiểm tra đơn DH_S2_SECRET");
            Assert.Equal(ShipperAssistantIntent.OrderLookup, aSecret.Intent);
            Assert.True(aSecret.IsClarification);
            Assert.DoesNotContain("Secret", aSecret.Summary);

            // Own order lookup succeeds
            var aOwn = await assistantSvc.AskAsync("NV_S1", "Shipper One", "Kiểm tra đơn DH_S1_ACT");
            Assert.Equal(ShipperAssistantIntent.OrderLookup, aOwn.Intent);
            Assert.False(aOwn.IsClarification);
            Assert.Contains("DH_S1_ACT", aOwn.Summary);

            // Mutation refused
            var aMut = await assistantSvc.AskAsync("NV_S1", "Shipper One", "Cập nhật giao thành công đơn DH_S1_ACT giúp tôi");
            Assert.Equal(ShipperAssistantIntent.MutationRefused, aMut.Intent);
            Assert.True(aMut.IsMutationRefused);

            // 3. Verify controllers end-to-end
            var userPrincipal = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, "U_S1"),
                new Claim(ClaimTypes.Role, RoleNames.Shipper)
            ], "Test"));

            var assistantCtrl = new ShipperAssistantController(assistantSvc, db)
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = userPrincipal } }
            };
            var idxRes = Assert.IsType<ViewResult>(await assistantCtrl.Index(default));
            Assert.IsType<ShipperAssistantViewModel>(idxRes.Model);

            var shiftSvc = new DeliveryShiftService(db);
            var shipperCtrl = new ShipperController(
                db, OperationalTestFactory.Environment(), shiftSvc,
                new DeliveryHandoverService(db, shiftSvc),
                OperationalTestFactory.Operations(db),
                routeAdvisor, insightsSvc)
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = userPrincipal } }
            };
            var insRes = Assert.IsType<ViewResult>(await shipperCtrl.Insights(default));
            var insModel = Assert.IsType<ShipperInsightsDto>(insRes.Model);
            Assert.Equal("NV_S1", insModel.ShipperId);

            // 4. Strictly read-only: zero DB mutations
            Assert.Equal(orderCountBefore, await db.DonHangs.CountAsync());
            Assert.Equal(journeyCountBefore, await db.HanhTrinhDonHangs.CountAsync());
            Assert.Equal(logCountBefore, await db.NhatKyHeThongs.CountAsync());
        }
        finally
        {
            await using var master = new SqlConnection(masterCs);
            await master.OpenAsync();
            await using var cmd = master.CreateCommand();
            cmd.CommandText = $"ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}];";
            await cmd.ExecuteNonQueryAsync();
        }
    }
}
