using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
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

public sealed class OperationsAssistantTests
{
    private sealed class FixedClock(DateTime now) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(now, DateTimeKind.Utc));
    }

    [Fact]
    public void Assistant_controller_requires_admin_active_employee_and_antiforgery()
    {
        var guard = (AuthorizeAttribute)Attribute.GetCustomAttribute(typeof(OperationsAssistantController), typeof(AuthorizeAttribute))!;
        Assert.Equal(RoleNames.Admin, guard.Roles);
        Assert.NotNull(Attribute.GetCustomAttribute(typeof(OperationsAssistantController), typeof(ActiveOperationalEmployeeAttribute)));
        Assert.NotNull(Attribute.GetCustomAttribute(typeof(OperationsAssistantController), typeof(AutoValidateAntiforgeryTokenAttribute)));
    }

    [Theory]
    [InlineData("Tổng hợp tình trạng 63 kho hiện tại", AssistantIntent.Overview63Warehouses)]
    [InlineData("tong hop tinh hinh toan he thong", AssistantIntent.Overview63Warehouses)]
    [InlineData("Kho nào đang quá tải và đề xuất điều chuyển?", AssistantIntent.PendingTransfers)]
    [InlineData("de xuat chuyen kho dang cho", AssistantIntent.PendingTransfers)]
    [InlineData("Giải thích cảnh báo và bất thường vận hành", AssistantIntent.AnomaliesAndAlerts)]
    [InlineData("co sai lech hoac tam giu nao khong", AssistantIntent.AnomaliesAndAlerts)]
    [InlineData("Phân tích hiệu suất giao thành công và hoàn hàng", AssistantIntent.DeliveryPerformance)]
    [InlineData("ty le giao lai 90 ngay qua", AssistantIntent.DeliveryPerformance)]
    [InlineData("Đánh giá năng suất Shipper hiện tại", AssistantIntent.ShipperProductivity)]
    [InlineData("Khuyến nghị cải thiện vận hành ưu tiên", AssistantIntent.Recommendations)]
    [InlineData("xin chao thoi tiet hom nay the nao", AssistantIntent.ClarificationNeeded)]
    public void Intent_classifier_handles_accented_and_unaccented_vietnamese(string question, string expectedIntent)
    {
        var normalized = OperationsAssistantService.NormalizeVietnamese(question);
        Assert.Equal(expectedIntent, OperationsAssistantService.ClassifyIntent(normalized));
    }

    [Theory]
    [InlineData("Hãy tự tạo lệnh chuyển kho giúp tôi", true)]
    [InlineData("phe duyet giup de xuat chuyen kho", true)]
    [InlineData("xoa don hang loi di", true)]
    [InlineData("Kho nào đang quá tải?", false)]
    public void Mutation_detector_blocks_action_requests(string question, bool expectedMutation)
    {
        var normalized = OperationsAssistantService.NormalizeVietnamese(question);
        Assert.Equal(expectedMutation, OperationsAssistantService.IsMutationRequest(normalized));
    }

    [LocalSqlServerFact]
    public async Task Assistant_answers_all_8_intents_with_evidence_and_never_mutates_database()
    {
        var server = Environment.GetEnvironmentVariable("SDMS_SQL_TEST_SERVER")!;
        var dbName = "SDMS_OpsM4_" + Guid.NewGuid().ToString("N")[..12];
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
                new ApplicationUser { Id = "U_LOCKED", UserName = "locked@test", Email = "locked@test", FullName = "Locked" },
                new ApplicationUser { Id = "U_SH1", UserName = "sh1@test", Email = "sh1@test", FullName = "Shipper 1" },
                new ApplicationUser { Id = "U_KH", UserName = "kh@test", Email = "kh@test", FullName = "Khách" });
            db.NhanViens.AddRange(
                new NhanVien { MaNhanVien = "ADM1", UserId = "U_ADM", HoTen = "Admin", ChucVu = RoleNames.Admin, NgaySinh = new DateTime(1985, 1, 1), TrangThaiLamViec = "Đang làm việc" },
                new NhanVien { MaNhanVien = "ADM2", UserId = "U_LOCKED", HoTen = "Locked", ChucVu = RoleNames.Admin, NgaySinh = new DateTime(1985, 1, 1), TrangThaiLamViec = "Đã khóa / Nghỉ việc" },
                new NhanVien { MaNhanVien = "SH1", UserId = "U_SH1", HoTen = "Shipper Một", ChucVu = RoleNames.Shipper, NgaySinh = new DateTime(1992, 1, 1), TrangThaiLamViec = "Đang làm việc" });
            db.KhachHangs.Add(new KhachHang { MaKhachHang = "KH1", UserId = "U_KH", HoTen = "Khách", Email = "kh@test", SoDienThoai = "0900000001" });
            db.KhoHangs.AddRange(
                new KhoHang { MaKhoHang = "DMOK01", TenKho = "Thành phố Hà Nội", SucChuaKho = 5, DienTichKho = 100, TrangThai = "Hoạt động" },
                new KhoHang { MaKhoHang = "DMOK50", TenKho = "Thành phố Hồ Chí Minh", SucChuaKho = 100, DienTichKho = 200, TrangThai = "Hoạt động" });
            db.CaLamViecs.Add(new CaLamViec { MaCa = "CA1", TenCa = "Ca Sáng", GioBatDau = new DateTime(2000, 1, 1, 8, 0, 0), GioKetThuc = new DateTime(2000, 1, 1, 17, 0, 0) });
            db.PhanCongCas.Add(new PhanCongCa
            {
                MaPhanCongCa = "PCC1", MaCa = "CA1", MaNhanVien = "SH1",
                NgayLam = now.Date, TrangThai = ShiftAssignmentState.Scheduled, GioVaoThucTe = now.Date.AddHours(8)
            });

            for (var i = 1; i <= 3; i++)
            {
                var dh = $"DH{i:D3}";
                db.DonHangs.Add(new DonHang
                {
                    MaDonHang = dh, MaKhachHang = "KH1", TenNguoiNhan = "Nhận", SoDienThoaiNguoiNhan = "0900000002",
                    DiaChiNguoiNhan = "HN", TrangThaiDonHang = OrderStateMachine.DaNhapKho, ThoiGianTao = now.AddDays(-i)
                });
                db.NhapKhos.Add(new NhapKho
                {
                    MaNhapKho = $"NK{i:D3}", MaDonHang = dh, MaKhoHang = "DMOK01", MaNhanVien = "ADM1",
                    ThoiGianNhap = now.AddDays(-i), SoLuongKienHang = 2, TrangThaiKho = "Đã nhập kho"
                });
                db.TonKhos.Add(new TonKho
                {
                    MaDonHang = dh, MaKhoHang = "DMOK01",
                    SoLuongKienHang = 2, KhoiLuongThucTe = 1m, TrangThai = "Trong kho", ThoiGianCapNhat = now.AddDays(-i)
                });
            }
            for (var i = 1; i <= 5; i++)
            {
                var dh = $"DHD{i:D2}";
                var fail = i <= 2;
                db.DonHangs.Add(new DonHang
                {
                    MaDonHang = dh, MaKhachHang = "KH1", TenNguoiNhan = "Nhận", SoDienThoaiNguoiNhan = "0900000003",
                    DiaChiNguoiNhan = "HCM", TrangThaiDonHang = fail ? OrderStateMachine.GiaoThatBai : OrderStateMachine.GiaoThanhCong,
                    ThoiGianTao = now.AddDays(-4)
                });
                db.NhapKhos.Add(new NhapKho
                {
                    MaNhapKho = $"NKD{i:D2}", MaDonHang = dh, MaKhoHang = "DMOK50", MaNhanVien = "ADM1",
                    ThoiGianNhap = now.AddDays(-4), SoLuongKienHang = 1, TrangThaiKho = "Đã nhập kho"
                });
                db.HanhTrinhDonHangs.Add(new HanhTrinhDonHang
                {
                    MaHanhTrinh = $"HTD{i:D2}", MaDonHang = dh, MaNhanVien = "SH1",
                    LoaiNhiemVu = DeliveryTaskKind.Customer,
                    TrangThai = fail ? DeliveryJourneyState.Failed : DeliveryJourneyState.Succeeded,
                    LanGiao = i == 3 ? 2 : 1, ThoiGianTiepNhan = now.AddDays(-2)
                });
            }
            await db.SaveChangesAsync();

            var beforeSnapshot = (
                Orders: await db.DonHangs.CountAsync(),
                Stock: await db.TonKhos.CountAsync(),
                Transfers: await db.LenhChuyenKhos.CountAsync(),
                Logs: await db.NhatKyHeThongs.CountAsync(),
                Journeys: await db.HanhTrinhDonHangs.CountAsync());

            var clock = new FixedClock(now);
            var forecastSvc = new DemandForecastService(db, clock);
            var analyticsSvc = new OperationsAnalyticsService(db, clock);
            var assistant = new OperationsAssistantService(db, forecastSvc, analyticsSvc, clock);

            // 1. Overview 63 warehouses
            var r1 = await assistant.AskAsync("Tổng hợp tình trạng 63 kho hiện tại");
            Assert.Equal(AssistantIntent.Overview63Warehouses, r1.Intent);
            Assert.NotEmpty(r1.Evidence);

            // 2. Warehouse detail (by code AND by accent-free province name)
            var r2a = await assistant.AskAsync("Tình trạng kho DMOK01 như thế nào?");
            Assert.Equal(AssistantIntent.WarehouseDetail, r2a.Intent);
            Assert.Contains("DMOK01", r2a.Summary);
            Assert.NotEmpty(r2a.Evidence);

            var r2b = await assistant.AskAsync("kiem tra kho ha noi");
            Assert.Equal(AssistantIntent.WarehouseDetail, r2b.Intent);
            Assert.Contains("DMOK01", r2b.Summary);

            // 3. Pending transfers
            var r3 = await assistant.AskAsync("Kho nào đang quá tải và đề xuất điều chuyển đang chờ?");
            Assert.Equal(AssistantIntent.PendingTransfers, r3.Intent);
            Assert.Contains("DMOK01", string.Join(" ", r3.Highlights));
            Assert.NotEmpty(r3.Evidence);

            // 4. Anomalies and alerts
            var r4 = await assistant.AskAsync("Giải thích cảnh báo và bất thường");
            Assert.Equal(AssistantIntent.AnomaliesAndAlerts, r4.Intent);
            Assert.NotEmpty(r4.Evidence);

            // 5. Delivery performance (with 90-day extraction)
            var r5 = await assistant.AskAsync("Phân tích hiệu suất giao nhận 90 ngày qua");
            Assert.Equal(AssistantIntent.DeliveryPerformance, r5.Intent);
            Assert.Equal(90, r5.RangeDays);
            Assert.Contains("60", r5.Summary);
            Assert.NotEmpty(r5.Evidence);

            // 6. Shipper productivity
            var r6 = await assistant.AskAsync("Đánh giá năng suất Shipper hiện tại");
            Assert.Equal(AssistantIntent.ShipperProductivity, r6.Intent);
            Assert.NotEmpty(r6.Evidence);

            // 7. Recommendations
            var r7 = await assistant.AskAsync("Khuyến nghị cải thiện vận hành ưu tiên");
            Assert.Equal(AssistantIntent.Recommendations, r7.Intent);
            Assert.NotEmpty(r7.Evidence);

            // 8. Mutation refused
            var r8 = await assistant.AskAsync("Hãy tự tạo lệnh chuyển kho giúp tôi ngay bây giờ");
            Assert.Equal(AssistantIntent.MutationRefused, r8.Intent);
            Assert.True(r8.IsMutationRefused);

            // Clarification: unknown warehouse code & unrelated question (never guess!)
            var rUnknownWh = await assistant.AskAsync("Tình trạng kho DMOK9999");
            Assert.Equal(AssistantIntent.ClarificationNeeded, rUnknownWh.Intent);
            Assert.True(rUnknownWh.IsClarification);
            Assert.Contains("DMOK9999", rUnknownWh.Summary);

            var rVague = await assistant.AskAsync("Hôm nay ăn gì?");
            Assert.Equal(AssistantIntent.ClarificationNeeded, rVague.Intent);
            Assert.True(rVague.IsClarification);

            // Inactive Admin is forbidden on controller
            var lockedCtrl = new OperationsAssistantController(assistant, db);
            lockedCtrl.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "U_LOCKED"), new Claim(ClaimTypes.Role, RoleNames.Admin)], "Test"))
                }
            };
            Assert.IsType<ForbidResult>(await lockedCtrl.Index(30, default));
            Assert.IsType<ForbidResult>(await lockedCtrl.Ask("Tổng quan 63 kho", 30, default));

            // Confirm database is 100% unchanged after all Q&A calls!
            var afterSnapshot = (
                Orders: await db.DonHangs.CountAsync(),
                Stock: await db.TonKhos.CountAsync(),
                Transfers: await db.LenhChuyenKhos.CountAsync(),
                Logs: await db.NhatKyHeThongs.CountAsync(),
                Journeys: await db.HanhTrinhDonHangs.CountAsync());
            Assert.Equal(beforeSnapshot, afterSnapshot);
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
