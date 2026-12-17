using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SDMS.Controllers;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;
using Xunit;

namespace SDMS.Tests;

public sealed class DemandForecastTests
{
    [Fact]
    public void Forecast_controller_requires_admin_role()
    {
        var guard = (AuthorizeAttribute)Attribute.GetCustomAttribute(typeof(DemandForecastController), typeof(AuthorizeAttribute))!;
        Assert.Equal(RoleNames.Admin, guard.Roles);
        Assert.NotNull(Attribute.GetCustomAttribute(typeof(DemandForecastController), typeof(ActiveOperationalEmployeeAttribute)));
        Assert.NotNull(Attribute.GetCustomAttribute(typeof(DemandForecastController), typeof(AutoValidateAntiforgeryTokenAttribute)));
    }

    [Fact]
    public void Short_series_uses_moving_average_and_never_predicts_negative_orders()
    {
        var (counts, method) = DemandForecastService.Predict([0, 0, 1, 2, 3, 4, 4], 5);
        Assert.Contains("Baseline", method);
        Assert.Equal(30, counts.Length);
        Assert.All(counts, count => Assert.True(count >= 0));
        Assert.All(counts, count => Assert.Equal(2, count));
    }

    [Fact]
    public void Long_active_series_returns_ssa_or_baseline_when_native_engine_is_unavailable()
    {
        var history = Enumerable.Range(0, 120).Select(day => 10 + day % 7).ToArray();
        var (counts, method) = DemandForecastService.Predict(history, 120);
        Assert.Contains(method, new[] { "ML.NET SSA", "Baseline: trung bình trượt 7 ngày" });
        Assert.Equal(30, counts.Length);
        Assert.All(counts, count => Assert.True(count >= 0));
    }

    [Fact]
    public void First_receipt_query_translates_to_sql_server_without_loading_orders()
    {
        using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=SDMS_QueryTranslationOnly;Trusted_Connection=True;TrustServerCertificate=True")
            .Options);
        var sql = DemandForecastService.FirstReceipts(db)
            .Where(x => x.ThoiGianNhap >= new DateTime(2026, 1, 1) && x.MaKhoHang == "K01")
            .GroupBy(x => x.ThoiGianNhap.Date)
            .Select(g => new { Date = g.Key, Count = g.Count() })
            .ToQueryString();
        Assert.Contains("NOT EXISTS", sql);
        Assert.Contains("MaDonHang", sql);
        Assert.Contains("GROUP BY", sql);
    }

    private sealed class FixedClock(DateTime now) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(now, DateTimeKind.Utc));
    }

    private sealed class MemoryTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    [LocalSqlServerFact]
    public async Task Overload_forecast_recommends_and_approves_transfer_with_valid_shift()
    {
        var server = Environment.GetEnvironmentVariable("SDMS_SQL_TEST_SERVER")!;
        var dbName = "SDMS_ForecastM2_" + Guid.NewGuid().ToString("N")[..12];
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
                new ApplicationUser { Id = "U_ADMIN", UserName = "admin@test", Email = "admin@test", FullName = "Admin" },
                new ApplicationUser { Id = "U_SHIP1", UserName = "ship1@test", Email = "ship1@test", FullName = "Shipper 1" },
                new ApplicationUser { Id = "U_SHIP2", UserName = "ship2@test", Email = "ship2@test", FullName = "Shipper 2" },
                new ApplicationUser { Id = "U_CUST", UserName = "cust@test", Email = "cust@test", FullName = "Customer" });
            db.NhanViens.AddRange(
                new NhanVien { MaNhanVien = "ADMIN1", UserId = "U_ADMIN", HoTen = "Admin", ChucVu = RoleNames.Admin, NgaySinh = new DateTime(1985, 1, 1), TrangThaiLamViec = "Đang làm việc" },
                new NhanVien { MaNhanVien = "SHIP1", UserId = "U_SHIP1", HoTen = "Shipper Hợp Lệ", ChucVu = RoleNames.Shipper, NgaySinh = new DateTime(1992, 1, 1), TrangThaiLamViec = "Đang làm việc" },
                new NhanVien { MaNhanVien = "SHIP2", UserId = "U_SHIP2", HoTen = "Shipper Không Ca", ChucVu = RoleNames.Shipper, NgaySinh = new DateTime(1993, 1, 1), TrangThaiLamViec = "Đang làm việc" });
            db.KhachHangs.Add(new KhachHang { MaKhachHang = "KH1", UserId = "U_CUST", HoTen = "Khách", Email = "cust@test", SoDienThoai = "0900000001" });
            db.KhoHangs.AddRange(
                new KhoHang { MaKhoHang = "K_SRC", TenKho = "Kho Nguồn", SucChuaKho = 5, DienTichKho = 100, TrangThai = "Hoạt động" },
                new KhoHang { MaKhoHang = "K_DST", TenKho = "Kho Đích", SucChuaKho = 100, DienTichKho = 200, TrangThai = "Hoạt động" });
            db.CaLamViecs.Add(new CaLamViec { MaCa = "CA1", TenCa = "Ca Sáng", GioBatDau = new DateTime(2000, 1, 1, 8, 0, 0), GioKetThuc = new DateTime(2000, 1, 1, 17, 0, 0) });
            db.PhanCongCas.Add(new PhanCongCa
            {
                MaPhanCongCa = "PCC1", MaNhanVien = "SHIP1", MaCa = "CA1",
                NgayLam = now.Date, TrangThai = ShiftAssignmentState.Scheduled,
                GioVaoThucTe = now.Date.AddHours(8)
            });

            for (var i = 1; i <= 3; i++)
            {
                var dh = $"DH{i:D3}";
                db.DonHangs.Add(new DonHang
                {
                    MaDonHang = dh, MaKhachHang = "KH1", TenNguoiNhan = "Người nhận", SoDienThoaiNguoiNhan = "0900000002",
                    DiaChiNguoiNhan = "Hà Nội", TrangThaiDonHang = OrderStateMachine.DaNhapKho, ThoiGianTao = now.AddDays(-i)
                });
                db.NhapKhos.Add(new NhapKho
                {
                    MaNhapKho = $"NK{i:D3}", MaDonHang = dh, MaKhoHang = "K_SRC", MaNhanVien = "ADMIN1",
                    ThoiGianNhap = now.AddDays(-i), SoLuongKienHang = 2, TrangThaiKho = "Đã nhập kho"
                });
                db.TonKhos.Add(new TonKho
                {
                    MaDonHang = dh, MaKhoHang = "K_SRC",
                    SoLuongKienHang = 2, KhoiLuongThucTe = 1.5m, TrangThai = "Trong kho", ThoiGianCapNhat = now.AddDays(-i)
                });
            }
            await db.SaveChangesAsync();

            var clock = new FixedClock(now);
            var service = new DemandForecastService(db, clock);
            var dto = await service.GetAsync(null);
            Assert.NotNull(dto?.Overload);
            Assert.Equal(2.00m, dto!.Overload!.Assumptions.SystemAveragePackagesPerOrder);
            var src = Assert.Single(dto.Overload.Warehouses, w => w.WarehouseId == "K_SRC");
            Assert.True(src.IsOverloaded7);
            var rec = Assert.Single(dto.Overload.Recommendations);
            Assert.Equal("K_SRC", rec.SourceWarehouseId);
            Assert.Equal("K_DST", rec.RecommendedDestinationId);
            Assert.Contains(rec.EligibleOrders, o => o.OrderId == "DH001");
            Assert.Single(dto.Overload.ActiveShiftShippers, s => s.ShipperId == "SHIP1");

            var controller = new DemandForecastController(service, db, new DeliveryShiftService(db), clock);
            var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "U_ADMIN"), new Claim(ClaimTypes.Role, RoleNames.Admin)], "Test")) };
            controller.ControllerContext = new ControllerContext { HttpContext = http };
            controller.TempData = new TempDataDictionary(http, new MemoryTempData());

            // Shipper without active shift must be rejected.
            await controller.ApproveTransfer("DH001", "K_DST", "SHIP2", "Test", null, default);
            Assert.Empty(await db.LenhChuyenKhos.ToListAsync());

            // Shipper with valid active shift creates transfer via existing business workflow.
            await controller.ApproveTransfer("DH001", "K_DST", "SHIP1", "Giảm tải K_SRC", null, default);
            var transfer = await db.LenhChuyenKhos.SingleAsync();
            Assert.Equal("DH001", transfer.MaDonHang);
            Assert.Equal("K_SRC", transfer.MaKhoNguon);
            Assert.Equal("K_DST", transfer.MaKhoDich);
            Assert.Equal("SHIP1", transfer.MaShipperLienKho);
            Assert.Equal("PCC1", transfer.MaPhanCongCa);
            Assert.Equal(WarehouseTransferState.WaitingForSourceExport, transfer.TrangThai);
            var order = await db.DonHangs.SingleAsync(d => d.MaDonHang == "DH001");
            Assert.Equal(OrderStateMachine.ChoChuyenKho, order.TrangThaiDonHang);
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

    [LocalSqlServerFact]
    public async Task Module2_enforces_capacity_no_duplicate_rejection_log_and_edge_cases()
    {
        var server = Environment.GetEnvironmentVariable("SDMS_SQL_TEST_SERVER")!;
        var dbName = "SDMS_ForecastM2Edge_" + Guid.NewGuid().ToString("N")[..12];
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
                new ApplicationUser { Id = "U_ADMIN", UserName = "admin@test", Email = "admin@test", FullName = "Admin" },
                new ApplicationUser { Id = "U_LOCKED", UserName = "locked@test", Email = "locked@test", FullName = "Locked Admin" },
                new ApplicationUser { Id = "U_SHIP1", UserName = "ship1@test", Email = "ship1@test", FullName = "Shipper 1" },
                new ApplicationUser { Id = "U_CUST", UserName = "cust@test", Email = "cust@test", FullName = "Customer" });
            db.NhanViens.AddRange(
                new NhanVien { MaNhanVien = "ADMIN1", UserId = "U_ADMIN", HoTen = "Admin", ChucVu = RoleNames.Admin, NgaySinh = new DateTime(1985, 1, 1), TrangThaiLamViec = "Đang làm việc" },
                new NhanVien { MaNhanVien = "ADMIN2", UserId = "U_LOCKED", HoTen = "Locked", ChucVu = RoleNames.Admin, NgaySinh = new DateTime(1985, 1, 1), TrangThaiLamViec = "Đã khóa / Nghỉ việc" },
                new NhanVien { MaNhanVien = "SHIP1", UserId = "U_SHIP1", HoTen = "Shipper Ca Hợp Lệ", ChucVu = RoleNames.Shipper, NgaySinh = new DateTime(1992, 1, 1), TrangThaiLamViec = "Đang làm việc" });
            db.KhachHangs.Add(new KhachHang { MaKhachHang = "KH1", UserId = "U_CUST", HoTen = "Khách", Email = "cust@test", SoDienThoai = "0900000001" });

            // 1. Empty warehouse, 2. Full overloaded source, 3. Tight destination (cap 3, current 1 -> fits one 2-pkg order, rejects second).
            db.KhoHangs.AddRange(
                new KhoHang { MaKhoHang = "K_EMPTY", TenKho = "Kho Trống", SucChuaKho = 2, DienTichKho = 50, TrangThai = "Hoạt động" },
                new KhoHang { MaKhoHang = "K_FULL", TenKho = "Kho Đầy", SucChuaKho = 4, DienTichKho = 100, TrangThai = "Hoạt động" },
                new KhoHang { MaKhoHang = "K_TIGHT", TenKho = "Kho Nhận Hẹp", SucChuaKho = 3, DienTichKho = 80, TrangThai = "Hoạt động" });

            // Two orders in K_FULL (2 packages each = 4/4), one order in K_TIGHT (1 package = 1/3).
            for (var i = 1; i <= 2; i++)
            {
                var dh = $"DHF{i:D2}";
                db.DonHangs.Add(new DonHang
                {
                    MaDonHang = dh, MaKhachHang = "KH1", TenNguoiNhan = "Nhận", SoDienThoaiNguoiNhan = "0900000002",
                    DiaChiNguoiNhan = "HN", TrangThaiDonHang = OrderStateMachine.DaNhapKho, ThoiGianTao = now.AddDays(-i)
                });
                db.NhapKhos.Add(new NhapKho
                {
                    MaNhapKho = $"NKF{i:D2}", MaDonHang = dh, MaKhoHang = "K_FULL", MaNhanVien = "ADMIN1",
                    ThoiGianNhap = now.AddDays(-i), SoLuongKienHang = 2, TrangThaiKho = "Đã nhập kho"
                });
                db.TonKhos.Add(new TonKho
                {
                    MaDonHang = dh, MaKhoHang = "K_FULL",
                    SoLuongKienHang = 2, KhoiLuongThucTe = 1m, TrangThai = "Trong kho", ThoiGianCapNhat = now.AddDays(-i)
                });
            }
            db.DonHangs.Add(new DonHang
            {
                MaDonHang = "DHT01", MaKhachHang = "KH1", TenNguoiNhan = "Nhận", SoDienThoaiNguoiNhan = "0900000003",
                DiaChiNguoiNhan = "HCM", TrangThaiDonHang = OrderStateMachine.DaNhapKho, ThoiGianTao = now.AddDays(-5)
            });
            db.NhapKhos.Add(new NhapKho
            {
                MaNhapKho = "NKT01", MaDonHang = "DHT01", MaKhoHang = "K_TIGHT", MaNhanVien = "ADMIN1",
                ThoiGianNhap = now.AddDays(-5), SoLuongKienHang = 1, TrangThaiKho = "Đã nhập kho"
            });
            db.TonKhos.Add(new TonKho
            {
                MaDonHang = "DHT01", MaKhoHang = "K_TIGHT",
                SoLuongKienHang = 1, KhoiLuongThucTe = 1m, TrangThai = "Trong kho", ThoiGianCapNhat = now.AddDays(-5)
            });
            // Add historical completed transfer + outbound export at K_TIGHT (respecting CK_XuatKho_MotLoaiHanhTrinh).
            db.DonHangs.Add(new DonHang
            {
                MaDonHang = "DH_HIST", MaKhachHang = "KH1", TenNguoiNhan = "Nhận", SoDienThoaiNguoiNhan = "0900000005",
                DiaChiNguoiNhan = "HCM", TrangThaiDonHang = OrderStateMachine.GiaoThanhCong, ThoiGianTao = now.AddDays(-6)
            });
            db.LenhChuyenKhos.Add(new LenhChuyenKho
            {
                MaLenhChuyen = "LCK_HIST", MaDonHang = "DH_HIST", MaKhoNguon = "K_TIGHT", MaKhoDich = "K_EMPTY",
                MaShipperLienKho = "SHIP1", MaNguoiTao = "ADMIN1", SoThuTuChang = 1,
                ThoiGianTao = now.AddDays(-3), TrangThai = WarehouseTransferState.Completed
            });
            db.XuatKhos.Add(new XuatKho
            {
                MaXuatKho = "XKT01", MaDonHang = "DH_HIST", MaKhoHang = "K_TIGHT", MaNhanVien = "ADMIN1",
                MaLenhChuyen = "LCK_HIST", ThoiGianXuat = now.AddDays(-2), SoLuongKienHang = 30, TrangThai = "Đã xác nhận xuất"
            });
            await db.SaveChangesAsync();

            var clock = new FixedClock(now);
            var service = new DemandForecastService(db, clock);

            // Case A: Empty warehouse + missing Shipper shift (no PhanCongCa yet).
            var dtoNoShift = await service.GetAsync(null);
            Assert.NotNull(dtoNoShift?.Overload);
            var emptyWh = Assert.Single(dtoNoShift!.Overload!.Warehouses, w => w.WarehouseId == "K_EMPTY");
            Assert.Equal(0, emptyWh.CurrentPackages);
            Assert.Equal(0, emptyWh.ProjectedPackages7);
            Assert.Equal(0, emptyWh.ProjectedPackages30);
            Assert.Equal("An toàn", emptyWh.StatusLabel);
            Assert.Empty(dtoNoShift.Overload.ActiveShiftShippers);
            var tightWh = Assert.Single(dtoNoShift.Overload.Warehouses, w => w.WarehouseId == "K_TIGHT");
            Assert.Equal(7, tightWh.OutboundPackages7);
            Assert.Equal(30, tightWh.OutboundPackages30);

            // Case B: Locked/inactive Admin is forbidden on ApproveTransfer and RejectRecommendation.
            var lockedController = new DemandForecastController(service, db, new DeliveryShiftService(db), clock);
            var lockedHttp = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "U_LOCKED"), new Claim(ClaimTypes.Role, RoleNames.Admin)], "Test")) };
            lockedController.ControllerContext = new ControllerContext { HttpContext = lockedHttp };
            lockedController.TempData = new TempDataDictionary(lockedHttp, new MemoryTempData());
            Assert.IsType<ForbidResult>(await lockedController.ApproveTransfer("DHF01", "K_TIGHT", "SHIP1", "x", null, default));
            Assert.IsType<ForbidResult>(await lockedController.RejectRecommendation("K_FULL", "K_TIGHT", "DHF01", "Không cần chuyển", null, default));

            // Add valid active shift for SHIP1.
            db.CaLamViecs.Add(new CaLamViec { MaCa = "CA1", TenCa = "Ca Sáng", GioBatDau = new DateTime(2000, 1, 1, 8, 0, 0), GioKetThuc = new DateTime(2000, 1, 1, 17, 0, 0) });
            db.PhanCongCas.Add(new PhanCongCa
            {
                MaPhanCongCa = "PCC1", MaNhanVien = "SHIP1", MaCa = "CA1",
                NgayLam = now.Date, TrangThai = ShiftAssignmentState.Scheduled,
                GioVaoThucTe = now.Date.AddHours(8)
            });
            await db.SaveChangesAsync();

            var adminController = new DemandForecastController(service, db, new DeliveryShiftService(db), clock);
            var adminHttp = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "U_ADMIN"), new Claim(ClaimTypes.Role, RoleNames.Admin)], "Test")) };
            adminController.ControllerContext = new ControllerContext { HttpContext = adminHttp };
            adminController.TempData = new TempDataDictionary(adminHttp, new MemoryTempData());

            // Case C: Missing Shipper fails cleanly.
            await adminController.ApproveTransfer("DHF01", "K_TIGHT", "NO_SUCH_SHIPPER", "Test", null, default);
            Assert.Empty(await db.LenhChuyenKhos.Where(l => WarehouseTransferState.ActiveStates.Contains(l.TrangThai)).ToListAsync());

            // Case D: Approve DHF01 (2 pkgs) -> K_TIGHT (1 + 2 = 3 <= 3) succeeds.
            await adminController.ApproveTransfer("DHF01", "K_TIGHT", "SHIP1", "Lần 1", null, default);
            Assert.Single(await db.LenhChuyenKhos.Where(l => WarehouseTransferState.ActiveStates.Contains(l.TrangThai)).ToListAsync());

            // Case E: Duplicate approval of DHF01 is blocked.
            await adminController.ApproveTransfer("DHF01", "K_TIGHT", "SHIP1", "Lần 2 trùng", null, default);
            Assert.Single(await db.LenhChuyenKhos.Where(l => WarehouseTransferState.ActiveStates.Contains(l.TrangThai)).ToListAsync());
            Assert.Contains("không thể tạo trùng", adminController.TempData["Error"]?.ToString() ?? "");

            // Case F: Approve DHF02 (2 pkgs) -> K_TIGHT (1 current + 2 incoming + 2 new = 5 > 3) is blocked by destination capacity!
            await adminController.ApproveTransfer("DHF02", "K_TIGHT", "SHIP1", "Vượt sức chứa", null, default);
            Assert.Single(await db.LenhChuyenKhos.Where(l => WarehouseTransferState.ActiveStates.Contains(l.TrangThai)).ToListAsync());
            Assert.Contains("vượt sức chứa", adminController.TempData["Error"]?.ToString() ?? "");

            // Case G: Make K_EMPTY full (cap 2, current 2) so NO destination warehouse can accept DHF02 (2 pkgs).
            db.DonHangs.Add(new DonHang
            {
                MaDonHang = "DHE01", MaKhachHang = "KH1", TenNguoiNhan = "Nhận", SoDienThoaiNguoiNhan = "0900000004",
                DiaChiNguoiNhan = "DN", TrangThaiDonHang = OrderStateMachine.DaNhapKho, ThoiGianTao = now.AddDays(-1)
            });
            db.TonKhos.Add(new TonKho
            {
                MaDonHang = "DHE01", MaKhoHang = "K_EMPTY",
                SoLuongKienHang = 2, KhoiLuongThucTe = 1m, TrangThai = "Trong kho", ThoiGianCapNhat = now.AddDays(-1)
            });
            await db.SaveChangesAsync();

            var dtoNoDest = await service.GetAsync(null);
            var recFull = Assert.Single(dtoNoDest!.Overload!.Recommendations, r => r.SourceWarehouseId == "K_FULL");
            Assert.Null(recFull.RecommendedDestinationId);
            Assert.Equal(0, recFull.DestinationSparePackages30);

            // Case H: Reject recommendation with short reason fails; valid reason saves audit log.
            await adminController.RejectRecommendation("K_FULL", null, "DHF02", "No", null, default);
            Assert.DoesNotContain(await db.NhatKyHeThongs.ToListAsync(), n => n.HanhDong == WarehouseTransferService.RejectionAuditAction);

            await adminController.RejectRecommendation("K_FULL", null, "DHF02", "Chờ giải phóng đơn giao trong ngày", null, default);
            var rejLog = Assert.Single(await db.NhatKyHeThongs.Where(n => n.HanhDong == WarehouseTransferService.RejectionAuditAction).ToListAsync());
            Assert.Equal("ADMIN1", rejLog.MaNhanVien);
            Assert.Contains("K_FULL", rejLog.DuLieuTacDong);
            Assert.Contains("Chờ giải phóng", rejLog.DuLieuTacDong);

            var dtoAfterReject = await service.GetAsync(null);
            Assert.Contains(dtoAfterReject!.Overload!.RecentRejections!, r => r.LogId == rejLog.MaNhatKy);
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
