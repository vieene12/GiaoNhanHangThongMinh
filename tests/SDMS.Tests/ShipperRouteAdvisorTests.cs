using System;
using System.Collections.Generic;
using System.Linq;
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

public sealed class ShipperRouteAdvisorTests
{
    private sealed class FixedClock(DateTime now) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(now, DateTimeKind.Utc));
    }

    [Fact]
    public void BuildPlanCore_groups_stops_by_cluster_and_prioritizes_redelivery_and_urgent_notes()
    {
        var now = new DateTime(2026, 12, 18, 9, 0, 0);
        var provRates = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase)
        {
            ["79"] = 20.0m,
            ["01"] = 4.0m
        };

        var deliveries = new List<HanhTrinhDonHang>
        {
            new()
            {
                MaHanhTrinh = "HT1", MaDonHang = "DH_Q1_A", TrangThai = "Đang giao",
                ThoiGianTiepNhan = now.AddMinutes(-30),
                DonHang = new DonHang
                {
                    MaDonHang = "DH_Q1_A", ProvinceCode = "01", ProvinceName = "Thành phố Hà Nội",
                    DistrictName = "Quận Hoàn Kiếm", WardName = "Phường Tràng Tiền",
                    AddressDetail = "12 Hai Bà Trưng, Hoàn Kiếm", DeliveryNote = "Gọi khi đến",
                    SoTienCOD = 150_000m, SoLanGiaoKhach = 0
                }
            },
            new()
            {
                MaHanhTrinh = "HT2", MaDonHang = "DH_Q3_URGENT", TrangThai = "Đang giao",
                ThoiGianTiepNhan = now.AddMinutes(-10),
                DonHang = new DonHang
                {
                    MaDonHang = "DH_Q3_URGENT", ProvinceCode = "79", ProvinceName = "Thành phố Hồ Chí Minh",
                    DistrictName = "Quận 3", WardName = "Phường Võ Thị Sáu",
                    AddressDetail = "105 Pasteur", DeliveryNote = "Giao gấp giờ hành chính",
                    SoTienCOD = 1_800_000m, SoLanGiaoKhach = 1
                }
            },
            new()
            {
                MaHanhTrinh = "HT3", MaDonHang = "DH_Q1_B", TrangThai = "Đang giao",
                ThoiGianTiepNhan = now.AddMinutes(-20),
                DonHang = new DonHang
                {
                    MaDonHang = "DH_Q1_B", ProvinceCode = "01", ProvinceName = "Thành phố Hà Nội",
                    DistrictName = "Quận Hoàn Kiếm", WardName = "Phường Tràng Tiền",
                    AddressDetail = "25 Tràng Tiền, Hoàn Kiếm", DeliveryNote = "Để lễ tân",
                    SoTienCOD = 0m, SoLanGiaoKhach = 0
                }
            },
            new()
            {
                MaHanhTrinh = "HT4", MaDonHang = "DH_Q3_NORMAL", TrangThai = "Đang giao",
                ThoiGianTiepNhan = now.AddMinutes(-5),
                DonHang = new DonHang
                {
                    MaDonHang = "DH_Q3_NORMAL", ProvinceCode = "79", ProvinceName = "Thành phố Hồ Chí Minh",
                    DistrictName = "Quận 3", WardName = "Phường Võ Thị Sáu",
                    AddressDetail = "88 Nam Kỳ Khởi Nghĩa", DeliveryNote = "Gọi trước",
                    SoTienCOD = 200_000m, SoLanGiaoKhach = 0
                }
            }
        };

        var plan = ShipperRouteAdvisorService.BuildPlanCore(deliveries, provRates, now);

        Assert.Equal(4, plan.TotalActiveStops);
        Assert.Equal(2, plan.ClusterCount);
        Assert.Equal(1, plan.HighRiskCount);
        Assert.Equal(1, plan.UrgentStopCount);

        // Cluster with urgent/redelivery stop (Quận 3) comes first, both stops grouped consecutively.
        Assert.Equal("DH_Q3_URGENT", plan.OrderedStops[0].OrderId);
        Assert.Equal(1, plan.OrderedStops[0].StopOrder);
        Assert.Equal("Cao", plan.OrderedStops[0].RiskLevel);
        Assert.Equal("Ưu tiên cao", plan.OrderedStops[0].PriorityLabel);

        Assert.Equal("DH_Q3_NORMAL", plan.OrderedStops[1].OrderId);
        Assert.Equal(2, plan.OrderedStops[1].StopOrder);
        Assert.Equal(plan.OrderedStops[0].ClusterKey, plan.OrderedStops[1].ClusterKey);

        // Second cluster (Hoàn Kiếm) grouped consecutively at #3 and #4.
        Assert.Equal("DH_Q1_A", plan.OrderedStops[2].OrderId);
        Assert.Equal("DH_Q1_B", plan.OrderedStops[3].OrderId);
        Assert.Equal("Thấp", plan.OrderedStops[2].RiskLevel);
        Assert.Equal(plan.OrderedStops[2].ClusterKey, plan.OrderedStops[3].ClusterKey);
    }

    [Fact]
    public void BuildPlanCore_handles_return_task_and_address_fallback()
    {
        var now = new DateTime(2026, 12, 18, 10, 0, 0);
        var deliveries = new List<HanhTrinhDonHang>
        {
            new()
            {
                MaHanhTrinh = "HT_RET", MaDonHang = "DH_RET1", TrangThai = "Đang giao",
                LoaiNhiemVu = DeliveryTaskKind.SenderReturn,
                ThoiGianTiepNhan = now,
                DonHang = new DonHang
                {
                    MaDonHang = "DH_RET1",
                    DiaChiHoanNguoiGui = "15 Lê Lợi, Quận 1, TP. Hồ Chí Minh",
                    DiaChiNguoiNhan = "99 Cầu Giấy, Hà Nội",
                    SoTienCOD = 0m
                }
            }
        };

        var plan = ShipperRouteAdvisorService.BuildPlanCore(deliveries, new Dictionary<string, decimal>(), now);

        Assert.Single(plan.OrderedStops);
        var stop = plan.OrderedStops[0];
        Assert.True(stop.IsReturnTask);
        Assert.Contains("Quận 1", stop.ClusterLabel);
        Assert.Contains(stop.PriorityReasons, r => r.Contains("hoàn trả", StringComparison.OrdinalIgnoreCase));
    }

    [LocalSqlServerFact]
    public async Task BuildPlanAsync_reads_sql_province_failure_rate_and_is_strictly_readonly()
    {
        var server = Environment.GetEnvironmentVariable("SDMS_SQL_TEST_SERVER")!;
        var dbName = "SDMS_ShipRoute_" + Guid.NewGuid().ToString("N")[..12];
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

            var now = new DateTime(2026, 12, 18, 11, 0, 0);
            db.Users.Add(new ApplicationUser { Id = "U_KH_SR", UserName = "khsr@test", Email = "khsr@test", FullName = "KH SR" });
            db.KhachHangs.Add(new KhachHang { MaKhachHang = "KH_SR", UserId = "U_KH_SR", HoTen = "KH SR", Email = "khsr@test", SoDienThoai = "0900000010" });

            // Seed 6 historical orders in province "79": 4 delivered, 2 failed/returned => 33.3% failure rate (>= 15%)
            for (var i = 1; i <= 6; i++)
            {
                db.DonHangs.Add(new DonHang
                {
                    MaDonHang = $"DH_HIST_{i}",
                    MaKhachHang = "KH_SR",
                    TenNguoiNhan = $"Khach {i}",
                    SoDienThoaiNguoiNhan = "0911111111",
                    ProvinceCode = "79",
                    ProvinceName = "Thành phố Hồ Chí Minh",
                    TrangThaiDonHang = i <= 4 ? OrderStateMachine.GiaoThanhCong : OrderStateMachine.GiaoThatBai,
                    ThoiGianTao = now.AddDays(-10 - i),
                    PhiGiaoHang = 25000
                });
            }

            var activeOrder = new DonHang
            {
                MaDonHang = "DH_ACTIVE_1",
                MaKhachHang = "KH_SR",
                TenNguoiNhan = "Nguyen Van X",
                SoDienThoaiNguoiNhan = "0912345678",
                ProvinceCode = "79",
                ProvinceName = "Thành phố Hồ Chí Minh",
                DistrictName = "Quận 1",
                WardName = "Phường Bến Nghé",
                AddressDetail = "12 ABC",
                SoTienCOD = 1_200_000m,
                SoLanGiaoKhach = 0,
                TrangThaiDonHang = OrderStateMachine.DangGiaoHang,
                ThoiGianTao = now.AddHours(-3),
                PhiGiaoHang = 25000
            };
            db.DonHangs.Add(activeOrder);
            await db.SaveChangesAsync();

            var orderCountBefore = await db.DonHangs.CountAsync();
            var logCountBefore = await db.NhatKyHeThongs.CountAsync();

            var activeDeliveries = new List<HanhTrinhDonHang>
            {
                new()
                {
                    MaHanhTrinh = "HT_ACT_1",
                    MaDonHang = activeOrder.MaDonHang,
                    TrangThai = "Đang giao",
                    ThoiGianTiepNhan = now.AddHours(-1),
                    DonHang = activeOrder
                }
            };

            var svc = new ShipperRouteAdvisorService(db, new FixedClock(now));
            var plan = await svc.BuildPlanAsync(activeDeliveries);

            Assert.Single(plan.OrderedStops);
            var stop = plan.OrderedStops[0];
            Assert.Equal("Cao", stop.RiskLevel);
            Assert.Contains(stop.RiskReasons, r => r.Contains("33.3%"));
            Assert.Equal("Phường Bến Nghé · Quận 1", stop.ClusterLabel);

            // Strictly read-only: zero DB mutations
            Assert.Equal(orderCountBefore, await db.DonHangs.CountAsync());
            Assert.Equal(logCountBefore, await db.NhatKyHeThongs.CountAsync());

            // Also verify ShipperController.MyDeliveries wires ViewBag.RoutePlan end-to-end
            db.Users.Add(new ApplicationUser { Id = "U_SHIP_SR", UserName = "shipsr@test", Email = "shipsr@test", FullName = "Shipper SR" });
            db.NhanViens.Add(new NhanVien
            {
                MaNhanVien = "NV_SR1", UserId = "U_SHIP_SR", HoTen = "Shipper SR",
                ChucVu = RoleNames.Shipper, TrangThaiLamViec = "Đang làm việc",
                Email = "shipsr@test", SoDienThoai = "0900000099"
            });
            db.HanhTrinhDonHangs.Add(new HanhTrinhDonHang
            {
                MaHanhTrinh = "HT_CTRL_1",
                MaDonHang = activeOrder.MaDonHang,
                MaNhanVien = "NV_SR1",
                TrangThai = "Đang giao",
                ThoiGianTiepNhan = now.AddMinutes(-20)
            });
            await db.SaveChangesAsync();

            var shiftSvc = new DeliveryShiftService(db);
            var handoverSvc = new DeliveryHandoverService(db, shiftSvc);
            var controller = new ShipperController(db, OperationalTestFactory.Environment(), shiftSvc, handoverSvc, OperationalTestFactory.Operations(db), svc)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext
                    {
                        User = new ClaimsPrincipal(new ClaimsIdentity(
                        [
                            new Claim(ClaimTypes.NameIdentifier, "U_SHIP_SR"),
                            new Claim(ClaimTypes.Role, RoleNames.Shipper)
                        ], "Test"))
                    }
                }
            };

            var actionResult = await controller.MyDeliveries();
            var viewResult = Assert.IsType<ViewResult>(actionResult);
            var viewPlan = Assert.IsType<ShipperRoutePlanDto>(viewResult.ViewData["RoutePlan"]);
            Assert.Single(viewPlan.OrderedStops);
            Assert.Equal("HT_CTRL_1", viewPlan.OrderedStops[0].JourneyId);
            Assert.Equal("Cao", viewPlan.OrderedStops[0].RiskLevel);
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
