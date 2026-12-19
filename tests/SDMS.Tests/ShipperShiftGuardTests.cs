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

public sealed class ShipperShiftGuardTests
{
    private sealed class FixedClock(DateTime now) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(now, DateTimeKind.Utc));
    }

    [Fact]
    public void EvaluateCore_flags_shift_overrun_cod_held_unreturned_and_weight_limit()
    {
        var now = new DateTime(2026, 12, 18, 17, 15, 0);
        var shift = new PhanCongCa
        {
            MaPhanCongCa = "PC_1",
            MaCa = "CA_CHIEU",
            NgayLam = now.Date,
            GioVaoThucTe = now.Date.AddHours(13),
            GioiHanKhoiLuong = 50m,
            CaLamViec = new CaLamViec { MaCa = "CA_CHIEU", TenCa = "Ca Chiều", GioBatDau = now.Date.AddHours(13), GioKetThuc = now.Date.AddHours(18) }
        };

        // 45 min left, 4 active orders * 20 min = 80 min needed => overrun + high risk
        var dto = ShipperShiftGuardService.EvaluateCore(
            shift, now.Date.AddHours(13), now.Date.AddHours(18),
            activeDeliveriesCount: 4, unreturnedFailedCount: 1,
            currentBatchWeightKg: 45m, avgMinutesPerDelivery: 20m,
            paceBasis: "Test", codHeldAmount: 750_000m, now: now);

        Assert.Equal("Cao", dto.RiskLevel);
        Assert.True(dto.IsLikelyToOverrunShift);
        Assert.False(dto.CanCleanlyCloseShift);
        Assert.Equal(45, dto.MinutesRemaining);
        Assert.Equal(80, dto.EstimatedMinutesNeeded);
        Assert.Equal(90.0m, dto.WeightUtilizationPercent);
        Assert.True(dto.Alerts.Count >= 4);
    }

    [Fact]
    public void EvaluateCore_reports_safe_when_no_blockers_remain()
    {
        var now = new DateTime(2026, 12, 18, 16, 0, 0);
        var shift = new PhanCongCa
        {
            MaPhanCongCa = "PC_SAFE",
            MaCa = "CA_CHIEU",
            NgayLam = now.Date,
            GioVaoThucTe = now.Date.AddHours(13),
            CaLamViec = new CaLamViec { MaCa = "CA_CHIEU", TenCa = "Ca Chiều", GioBatDau = now.Date.AddHours(13), GioKetThuc = now.Date.AddHours(18) }
        };

        var dto = ShipperShiftGuardService.EvaluateCore(
            shift, now.Date.AddHours(13), now.Date.AddHours(18),
            activeDeliveriesCount: 0, unreturnedFailedCount: 0,
            currentBatchWeightKg: 0m, avgMinutesPerDelivery: 15m,
            paceBasis: "Test", codHeldAmount: 0m, now: now);

        Assert.Equal("An toàn", dto.RiskLevel);
        Assert.False(dto.IsLikelyToOverrunShift);
        Assert.True(dto.CanCleanlyCloseShift);
        Assert.Empty(dto.Alerts);
    }

    [LocalSqlServerFact]
    public async Task ShiftGuard_computes_real_pace_cod_and_wires_WorkSchedule_and_Operations_readonly()
    {
        var server = Environment.GetEnvironmentVariable("SDMS_SQL_TEST_SERVER")!;
        var dbName = "SDMS_ShiftGuard_" + Guid.NewGuid().ToString("N")[..12];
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

            var now = new DateTime(2026, 12, 18, 17, 0, 0);
            db.Users.AddRange(
                new ApplicationUser { Id = "U_SG1", UserName = "sg1@test", Email = "sg1@test", FullName = "Shipper Guard" },
                new ApplicationUser { Id = "U_K_SG", UserName = "ksg@test", Email = "ksg@test", FullName = "Khach Guard" });
            db.NhanViens.Add(new NhanVien
            {
                MaNhanVien = "NV_SG1", UserId = "U_SG1", HoTen = "Shipper Guard",
                ChucVu = RoleNames.Shipper, TrangThaiLamViec = "Đang làm việc",
                Email = "sg1@test", SoDienThoai = "0900000301"
            });
            db.KhachHangs.Add(new KhachHang { MaKhachHang = "KH_SG1", UserId = "U_K_SG", HoTen = "Khach Guard", Email = "ksg@test", SoDienThoai = "0900000302" });

            db.CaLamViecs.Add(new CaLamViec
            {
                MaCa = "CA_SG", TenCa = "Ca Chiều",
                GioBatDau = now.Date.AddHours(13), GioKetThuc = now.Date.AddHours(18)
            });
            db.PhanCongCas.Add(new PhanCongCa
            {
                MaPhanCongCa = "PC_SG1", MaNhanVien = "NV_SG1", MaCa = "CA_SG",
                NgayLam = now.Date, TrangThai = ShiftAssignmentState.Scheduled,
                GioVaoThucTe = now.Date.AddHours(13), GioiHanKhoiLuong = 20m
            });

            // 3 historical completed deliveries (30m each => avg 30.0 min/order)
            for (var i = 1; i <= 3; i++)
            {
                db.DonHangs.Add(new DonHang
                {
                    MaDonHang = $"DH_SG_H{i}", MaKhachHang = "KH_SG1", TenNguoiNhan = $"H{i}", SoDienThoaiNguoiNhan = "0911111111",
                    TrangThaiDonHang = OrderStateMachine.GiaoThanhCong, ThoiGianTao = now.AddDays(-i), PhiGiaoHang = 20000
                });
                db.HanhTrinhDonHangs.Add(new HanhTrinhDonHang
                {
                    MaHanhTrinh = $"HT_SG_H{i}", MaDonHang = $"DH_SG_H{i}", MaNhanVien = "NV_SG1",
                    TrangThai = DeliveryJourneyState.Succeeded,
                    ThoiGianTiepNhan = now.AddDays(-i), ThoiGianHoanThanh = now.AddDays(-i).AddMinutes(30)
                });
            }

            // 3 active deliveries (need 3*30 = 90m > 60m left in shift => overrun!) + 1 unreturned failed + 400k COD held
            for (var i = 1; i <= 3; i++)
            {
                db.DonHangs.Add(new DonHang
                {
                    MaDonHang = $"DH_SG_A{i}", MaKhachHang = "KH_SG1", TenNguoiNhan = $"A{i}", SoDienThoaiNguoiNhan = "0911111111",
                    TrangThaiDonHang = OrderStateMachine.DangGiaoHang, TongKhoiLuong = 6m, KhoiLuongThucTe = 6m,
                    ThoiGianTao = now.AddHours(-2), PhiGiaoHang = 20000
                });
                db.HanhTrinhDonHangs.Add(new HanhTrinhDonHang
                {
                    MaHanhTrinh = $"HT_SG_A{i}", MaDonHang = $"DH_SG_A{i}", MaNhanVien = "NV_SG1",
                    TrangThai = DeliveryJourneyState.Delivering, ThoiGianTiepNhan = now.AddHours(-1)
                });
            }

            db.DonHangs.Add(new DonHang
            {
                MaDonHang = "DH_SG_FAIL", MaKhachHang = "KH_SG1", TenNguoiNhan = "Fail", SoDienThoaiNguoiNhan = "0911111111",
                TrangThaiDonHang = OrderStateMachine.GiaoThatBai, ThoiGianTao = now.AddHours(-3), PhiGiaoHang = 20000
            });
            db.HanhTrinhDonHangs.Add(new HanhTrinhDonHang
            {
                MaHanhTrinh = "HT_SG_FAIL", MaDonHang = "DH_SG_FAIL", MaNhanVien = "NV_SG1",
                TrangThai = DeliveryJourneyState.Failed, ThoiGianTiepNhan = now.AddHours(-2)
            });

            db.ThanhToans.Add(new ThanhToan
            {
                MaThanhToan = "TT_SG_1", MaDonHang = "DH_SG_H1", MaShipper = "NV_SG1",
                PhuongThucThanhToan = "COD", TrangThaiThanhToan = "Đã thu hộ",
                CodExpected = 400_000m, CodCollected = 400_000m, ThoiGianThanhToan = now.AddDays(-1)
            });

            await db.SaveChangesAsync();

            var orderCountBefore = await db.DonHangs.CountAsync();
            var logCountBefore = await db.NhatKyHeThongs.CountAsync();

            var guardSvc = new ShipperShiftGuardService(db, new FixedClock(now));
            var dto = await guardSvc.EvaluateAsync("NV_SG1");

            Assert.Equal("Cao", dto.RiskLevel);
            Assert.Equal(30.0m, dto.AvgMinutesPerDelivery);
            Assert.Equal(90, dto.EstimatedMinutesNeeded);
            Assert.Equal(60, dto.MinutesRemaining);
            Assert.True(dto.IsLikelyToOverrunShift);
            Assert.Equal(400_000m, dto.CodHeldAmount);
            Assert.Equal(1, dto.UnreturnedFailedCount);
            Assert.Equal(18m, dto.CurrentBatchWeightKg);
            Assert.Equal(90.0m, dto.WeightUtilizationPercent);
            Assert.False(dto.CanCleanlyCloseShift);

            // Verify WorkSchedule & Operations both wire ViewBag.ShiftGuard
            var shiftSvc = new DeliveryShiftService(db);
            var controller = new ShipperController(
                db, OperationalTestFactory.Environment(), shiftSvc,
                new DeliveryHandoverService(db, shiftSvc),
                OperationalTestFactory.Operations(db),
                shiftGuard: guardSvc)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext
                    {
                        User = new ClaimsPrincipal(new ClaimsIdentity(
                        [
                            new Claim(ClaimTypes.NameIdentifier, "U_SG1"),
                            new Claim(ClaimTypes.Role, RoleNames.Shipper)
                        ], "Test"))
                    }
                }
            };

            var wsView = Assert.IsType<ViewResult>(await controller.WorkSchedule());
            Assert.IsType<ShipperShiftGuardDto>(wsView.ViewData["ShiftGuard"]);

            var opsView = Assert.IsType<ViewResult>(await controller.Operations());
            Assert.IsType<ShipperShiftGuardDto>(opsView.ViewData["ShiftGuard"]);

            // Strictly read-only
            Assert.Equal(orderCountBefore, await db.DonHangs.CountAsync());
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
