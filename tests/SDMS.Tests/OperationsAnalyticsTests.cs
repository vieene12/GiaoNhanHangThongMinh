using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SDMS.Controllers;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;
using Xunit;

namespace SDMS.Tests;

public sealed class OperationsAnalyticsTests
{
    private sealed class FixedClock(DateTime now) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(now, DateTimeKind.Utc));
    }

    [Fact]
    public void Operations_analytics_controller_requires_admin_and_active_employee()
    {
        var guard = (AuthorizeAttribute)Attribute.GetCustomAttribute(typeof(OperationsAnalyticsController), typeof(AuthorizeAttribute))!;
        Assert.Equal(RoleNames.Admin, guard.Roles);
        Assert.NotNull(Attribute.GetCustomAttribute(typeof(OperationsAnalyticsController), typeof(ActiveOperationalEmployeeAttribute)));
    }

    [Fact]
    public void Outcome_summary_computes_exact_success_failure_redelivery_and_return_rates()
    {
        var now = new DateTime(2026, 12, 15, 10, 0, 0);
        var empty = OperationsAnalyticsService.ComputeOutcomeSummary([]);
        Assert.Equal(0m, empty.SuccessRate);
        Assert.Equal(0m, empty.FailureRate);
        Assert.Equal(0m, empty.RedeliveryRate);
        Assert.Equal(0m, empty.ReturnRate);

        var rows = new OperationsAnalyticsService.JourneyRow[]
        {
            new("HT1", "DH1", "S1", DeliveryTaskKind.Customer, DeliveryJourneyState.Succeeded, 1, now, null, "K1"),
            new("HT2", "DH2", "S1", DeliveryTaskKind.Customer, DeliveryJourneyState.Succeeded, 2, now, null, "K1"),
            new("HT3", "DH3", "S1", DeliveryTaskKind.Customer, DeliveryJourneyState.Failed, 1, now, null, "K1"),
            new("HT4", "DH4", "S1", DeliveryTaskKind.Customer, DeliveryJourneyState.Delivering, 1, now, null, "K1"),
            new("HT5", "DH3", "S1", DeliveryTaskKind.SenderReturn, DeliveryTaskKind.Returned, 1, now, null, "K1")
        };

        var summary = OperationsAnalyticsService.ComputeOutcomeSummary(rows);
        Assert.Equal(4, summary.TotalCustomerJourneys);
        Assert.Equal(2, summary.SucceededCount);
        Assert.Equal(1, summary.FailedCount);
        Assert.Equal(1, summary.ActiveCount);
        Assert.Equal(1, summary.RedeliveryCount);
        Assert.Equal(1, summary.ReturnSucceededCount);
        Assert.Equal(66.7m, summary.SuccessRate);
        Assert.Equal(33.3m, summary.FailureRate);
        Assert.Equal(25.0m, summary.RedeliveryRate);
        Assert.Equal(20.0m, summary.ReturnRate);
    }

    [LocalSqlServerFact]
    public async Task Analytics_detects_anomalies_compares_warehouses_and_periods_and_recommends_actions()
    {
        var server = Environment.GetEnvironmentVariable("SDMS_SQL_TEST_SERVER")!;
        var dbName = "SDMS_OpsM3_" + Guid.NewGuid().ToString("N")[..12];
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

            var now = new DateTime(2026, 12, 15, 10, 0, 0);
            db.Users.AddRange(
                new ApplicationUser { Id = "U_ADM", UserName = "adm@test", Email = "adm@test", FullName = "Admin" },
                new ApplicationUser { Id = "U_SH1", UserName = "sh1@test", Email = "sh1@test", FullName = "Shipper Tốt" },
                new ApplicationUser { Id = "U_SH2", UserName = "sh2@test", Email = "sh2@test", FullName = "Shipper Yếu" },
                new ApplicationUser { Id = "U_KH", UserName = "kh@test", Email = "kh@test", FullName = "Khách" });
            db.NhanViens.AddRange(
                new NhanVien { MaNhanVien = "ADM1", UserId = "U_ADM", HoTen = "Admin", ChucVu = RoleNames.Admin, NgaySinh = new DateTime(1985, 1, 1), TrangThaiLamViec = "Đang làm việc" },
                new NhanVien { MaNhanVien = "SH1", UserId = "U_SH1", HoTen = "Shipper Tốt", ChucVu = RoleNames.Shipper, NgaySinh = new DateTime(1992, 1, 1), TrangThaiLamViec = "Đang làm việc" },
                new NhanVien { MaNhanVien = "SH2", UserId = "U_SH2", HoTen = "Shipper Yếu", ChucVu = RoleNames.Shipper, NgaySinh = new DateTime(1993, 1, 1), TrangThaiLamViec = "Đang làm việc" });
            db.KhachHangs.Add(new KhachHang { MaKhachHang = "KH1", UserId = "U_KH", HoTen = "Khách", Email = "kh@test", SoDienThoai = "0900000001" });
            db.KhoHangs.AddRange(
                new KhoHang { MaKhoHang = "K_A", TenKho = "Kho Quá Tải", SucChuaKho = 10, DienTichKho = 100, TrangThai = "Hoạt động" },
                new KhoHang { MaKhoHang = "K_B", TenKho = "Kho Ổn Định", SucChuaKho = 100, DienTichKho = 200, TrangThai = "Hoạt động" });
            db.CaLamViecs.Add(new CaLamViec { MaCa = "CA1", TenCa = "Ca Sáng", GioBatDau = new DateTime(2000, 1, 1, 8, 0, 0), GioKetThuc = new DateTime(2000, 1, 1, 17, 0, 0) });
            db.PhanCongCas.AddRange(
                new PhanCongCa { MaPhanCongCa = "PCC1", MaCa = "CA1", MaNhanVien = "SH1", NgayLam = now.Date.AddDays(-2), TrangThai = ShiftAssignmentState.Closed, GioVaoThucTe = now.Date.AddDays(-2).AddHours(8) },
                new PhanCongCa { MaPhanCongCa = "PCC2", MaCa = "CA1", MaNhanVien = "SH2", NgayLam = now.Date.AddDays(-2), TrangThai = ShiftAssignmentState.Closed, GioVaoThucTe = now.Date.AddDays(-2).AddHours(8) });

            // Seed 6 orders at K_A (3 failed, 3 succeeded by SH2, plus 1 redelivery and 1 return) + held/full stock (10/10).
            for (var i = 1; i <= 6; i++)
            {
                var dh = $"DHA{i:D2}";
                var failed = i <= 3;
                db.DonHangs.Add(new DonHang
                {
                    MaDonHang = dh, MaKhachHang = "KH1", TenNguoiNhan = "Nhận", SoDienThoaiNguoiNhan = "0900000002",
                    DiaChiNguoiNhan = "HN", TrangThaiDonHang = failed ? OrderStateMachine.GiaoThatBai : OrderStateMachine.GiaoThanhCong,
                    ThoiGianTao = now.AddDays(-5)
                });
                db.NhapKhos.Add(new NhapKho
                {
                    MaNhapKho = $"NKA{i:D2}", MaDonHang = dh, MaKhoHang = "K_A", MaNhanVien = "ADM1",
                    ThoiGianNhap = now.AddDays(-5), SoLuongKienHang = 2, TrangThaiKho = "Đã nhập kho"
                });
                db.HanhTrinhDonHangs.Add(new HanhTrinhDonHang
                {
                    MaHanhTrinh = $"HTA{i:D2}", MaDonHang = dh, MaNhanVien = "SH2",
                    LoaiNhiemVu = DeliveryTaskKind.Customer,
                    TrangThai = failed ? DeliveryJourneyState.Failed : DeliveryJourneyState.Succeeded,
                    LanGiao = i == 4 ? 2 : 1,
                    ThoiGianTiepNhan = now.AddDays(-3)
                });
            }
            // Add held & in-stock packages at K_A totaling 10/10 (100% full, 2 held).
            db.DonHangs.AddRange(
                new DonHang { MaDonHang = "DH_HOLD", MaKhachHang = "KH1", TenNguoiNhan = "Nhận", SoDienThoaiNguoiNhan = "0900000003", DiaChiNguoiNhan = "HN", TrangThaiDonHang = WarehouseRules.Held, ThoiGianTao = now.AddDays(-2) },
                new DonHang { MaDonHang = "DH_STK", MaKhachHang = "KH1", TenNguoiNhan = "Nhận", SoDienThoaiNguoiNhan = "0900000004", DiaChiNguoiNhan = "HN", TrangThaiDonHang = OrderStateMachine.DaNhapKho, ThoiGianTao = now.AddDays(-2) });
            db.TonKhos.AddRange(
                new TonKho { MaDonHang = "DH_HOLD", MaKhoHang = "K_A", SoLuongKienHang = 2, KhoiLuongThucTe = 1m, TrangThai = WarehouseRules.HoldStock, ThoiGianCapNhat = now.AddDays(-2) },
                new TonKho { MaDonHang = "DH_STK", MaKhoHang = "K_A", SoLuongKienHang = 8, KhoiLuongThucTe = 2m, TrangThai = "Trong kho", ThoiGianCapNhat = now.AddDays(-2) });

            // Add pending transfer discrepancy involving K_A -> K_B.
            db.LenhChuyenKhos.Add(new LenhChuyenKho
            {
                MaLenhChuyen = "LCK_ERR", MaDonHang = "DH_STK", MaKhoNguon = "K_A", MaKhoDich = "K_B",
                MaShipperLienKho = "SH1", MaNguoiTao = "ADM1", SoThuTuChang = 1,
                ThoiGianTao = now.AddDays(-1), TrangThai = WarehouseTransferState.AwaitingDiscrepancyResolution
            });
            db.SaiLechBanGiaos.Add(new SaiLechBanGiao
            {
                MaSaiLech = "SL01", MaLenhChuyen = "LCK_ERR", GiaiDoan = TransferDiscrepancyStage.Pickup,
                SoKienDuKien = 8, SoKienThucNhan = 7, ChenhLech = -1, LoaiSaiLech = "Thiếu",
                MoTa = "Thiếu 1 kiện", TrangThai = WarehouseTransferWorkflow.Pending, ThoiGianGhiNhan = now.AddDays(-1)
            });

            // Seed 5 succeeded orders at K_B by SH1 in current period + 2 succeeded in previous period.
            for (var i = 1; i <= 5; i++)
            {
                var dh = $"DHB{i:D2}";
                db.DonHangs.Add(new DonHang
                {
                    MaDonHang = dh, MaKhachHang = "KH1", TenNguoiNhan = "Nhận", SoDienThoaiNguoiNhan = "0900000005",
                    DiaChiNguoiNhan = "HCM", TrangThaiDonHang = OrderStateMachine.GiaoThanhCong, ThoiGianTao = now.AddDays(-4)
                });
                db.NhapKhos.Add(new NhapKho
                {
                    MaNhapKho = $"NKB{i:D2}", MaDonHang = dh, MaKhoHang = "K_B", MaNhanVien = "ADM1",
                    ThoiGianNhap = now.AddDays(-4), SoLuongKienHang = 1, TrangThaiKho = "Đã nhập kho"
                });
                db.HanhTrinhDonHangs.Add(new HanhTrinhDonHang
                {
                    MaHanhTrinh = $"HTB{i:D2}", MaDonHang = dh, MaNhanVien = "SH1",
                    LoaiNhiemVu = DeliveryTaskKind.Customer, TrangThai = DeliveryJourneyState.Succeeded,
                    LanGiao = 1, ThoiGianTiepNhan = now.AddDays(-2)
                });
            }
            for (var i = 1; i <= 2; i++)
            {
                var dh = $"DHP{i:D2}";
                db.DonHangs.Add(new DonHang
                {
                    MaDonHang = dh, MaKhachHang = "KH1", TenNguoiNhan = "Nhận", SoDienThoaiNguoiNhan = "0900000006",
                    DiaChiNguoiNhan = "HCM", TrangThaiDonHang = OrderStateMachine.GiaoThanhCong, ThoiGianTao = now.AddDays(-45)
                });
                db.NhapKhos.Add(new NhapKho
                {
                    MaNhapKho = $"NKP{i:D2}", MaDonHang = dh, MaKhoHang = "K_B", MaNhanVien = "ADM1",
                    ThoiGianNhap = now.AddDays(-45), SoLuongKienHang = 1, TrangThaiKho = "Đã nhập kho"
                });
                db.HanhTrinhDonHangs.Add(new HanhTrinhDonHang
                {
                    MaHanhTrinh = $"HTP{i:D2}", MaDonHang = dh, MaNhanVien = "SH1",
                    LoaiNhiemVu = DeliveryTaskKind.Customer, TrangThai = DeliveryJourneyState.Succeeded,
                    LanGiao = 1, ThoiGianTiepNhan = now.AddDays(-40)
                });
            }
            await db.SaveChangesAsync();

            var service = new OperationsAnalyticsService(db, new FixedClock(now));

            // Invalid filters return null.
            Assert.Null(await service.AnalyzeAsync(warehouseId: "INVALID"));
            Assert.Null(await service.AnalyzeAsync(fromDate: new DateOnly(2026, 12, 20), toDate: new DateOnly(2026, 12, 10)));

            // Full 30-day analysis comparing K_A vs K_B.
            var dto = await service.AnalyzeAsync(rangeDays: 30, warehouseId: null, compareWarehouseId: "K_B");
            Assert.NotNull(dto);
            Assert.Equal(2, dto!.Warehouses.Count);
            Assert.Equal(11, dto.Summary.TotalCustomerJourneys);
            Assert.Equal(8, dto.Summary.SucceededCount);
            Assert.Equal(3, dto.Summary.FailedCount);
            Assert.Equal(2, dto.Comparison.PreviousSummary.SucceededCount);
            Assert.Equal(9, dto.Comparison.CompletedJourneysDelta);

            var whA = Assert.Single(dto.Warehouses, w => w.WarehouseId == "K_A");
            Assert.Equal(100.0m, whA.UtilizationPercent);
            Assert.Equal(2, whA.HeldStockPackages);
            Assert.Equal(1, whA.PendingDiscrepancyCount);
            Assert.Equal("Bất thường", whA.HealthStatus);

            var sh1 = Assert.Single(dto.Shippers, s => s.ShipperId == "SH1");
            Assert.Equal("Cao", sh1.ProductivityTier);
            var sh2 = Assert.Single(dto.Shippers, s => s.ShipperId == "SH2");
            Assert.Equal("Cần hỗ trợ", sh2.ProductivityTier);

            Assert.Contains(dto.Anomalies, a => a.EntityId == "K_A" && a.Category == "Kho hàng");
            Assert.Contains(dto.Anomalies, a => a.EntityId == "K_A" && a.Category == "Chuyển kho");
            Assert.Contains(dto.Anomalies, a => a.EntityId == "SH2" && a.Category == "Shipper");
            Assert.NotEmpty(dto.Recommendations);
            Assert.Contains(dto.Recommendations, r => r.ActionController == "DemandForecast");
            Assert.Contains(dto.Recommendations, r => r.ActionController == "Admin" && r.ActionName == "WarehouseTransfers");

            // Cross-module consistency between Module 1/2 (DemandForecastService) and Module 3 (OperationsAnalyticsService).
            var forecast = await new DemandForecastService(db, new FixedClock(now)).GetAsync(null);
            Assert.NotNull(forecast?.Overload);
            // Module 1 first-receipt history must equal distinct first receipts (6 at K_A + 7 at K_B = 13, no double-count).
            Assert.Equal(13, forecast!.History.Sum(h => h.Count));
            // Module 2 and Module 3 must report identical current stock and capacity for every warehouse.
            foreach (var whM2 in forecast.Overload!.Warehouses)
            {
                var whM3 = Assert.Single(dto.Warehouses, w => w.WarehouseId == whM2.WarehouseId);
                Assert.Equal(whM2.Capacity, whM3.Capacity);
                Assert.Equal(whM2.CurrentPackages, whM3.CurrentStockPackages);
            }
            // Module 3 warehouse journey sum and shipper journey sum must equal summary total (no double-counting).
            Assert.Equal(dto.Summary.TotalCustomerJourneys, dto.Warehouses.Sum(w => w.CustomerJourneys));
            Assert.Equal(dto.Summary.TotalCustomerJourneys + dto.Summary.ReturnSucceededCount + dto.Summary.ReturnFailedCount,
                dto.Shippers.Sum(s => s.TotalJourneys));
        }
        finally
        {
            await using var master = new SqlConnection(masterCs);
            await master.OpenAsync();
            await using var drop = master.CreateCommand();
            drop.CommandText = $"IF DB_ID(N'{dbName}') IS NOT NULL BEGIN ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}]; END";
            await drop.ExecuteNonQueryAsync();
        }
    }
}
