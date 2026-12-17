using System;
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

public sealed class CustomerAssistantTests
{
    private sealed class FixedClock(DateTime now) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(now, DateTimeKind.Utc));
    }

    [Fact]
    public void Customer_assistant_controller_requires_customer_role_and_antiforgery()
    {
        var guard = (AuthorizeAttribute)Attribute.GetCustomAttribute(typeof(CustomerAssistantController), typeof(AuthorizeAttribute))!;
        Assert.Equal(RoleNames.Customer, guard.Roles);
        Assert.NotNull(Attribute.GetCustomAttribute(typeof(CustomerAssistantController), typeof(AutoValidateAntiforgeryTokenAttribute)));
    }

    [Theory]
    [InlineData("Có đơn nào đang chờ xác nhận phí không?", CustomerAssistantIntent.FeeAndHoldStatus)]
    [InlineData("don nao bi tam giu tai kho", CustomerAssistantIntent.FeeAndHoldStatus)]
    [InlineData("Tổng tiền COD của tôi là bao nhiêu?", CustomerAssistantIntent.CodSummary)]
    [InlineData("doi soat tien thu ho", CustomerAssistantIntent.CodSummary)]
    [InlineData("Thống kê tỷ lệ giao thành công của tôi", CustomerAssistantIntent.DeliverySummary)]
    [InlineData("Các đơn hàng đang vận chuyển của tôi", CustomerAssistantIntent.ActiveOrders)]
    [InlineData("hom nay an gi", CustomerAssistantIntent.ClarificationNeeded)]
    public void Customer_intent_classifier_handles_accented_and_unaccented_text(string question, string expected)
    {
        var normalized = OperationsAssistantService.NormalizeVietnamese(question);
        Assert.Equal(expected, CustomerAssistantService.ClassifyIntent(normalized));
    }

    [LocalSqlServerFact]
    public async Task Customer_assistant_isolates_customer_data_answers_all_intents_and_never_mutates_db()
    {
        var server = Environment.GetEnvironmentVariable("SDMS_SQL_TEST_SERVER")!;
        var dbName = "SDMS_CustAI_" + Guid.NewGuid().ToString("N")[..12];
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

            var now = new DateTime(2026, 12, 15, 16, 0, 0);
            db.Users.AddRange(
                new ApplicationUser { Id = "U_KH1", UserName = "kh1@test", Email = "kh1@test", FullName = "Khách Một" },
                new ApplicationUser { Id = "U_KH2", UserName = "kh2@test", Email = "kh2@test", FullName = "Khách Hai" },
                new ApplicationUser { Id = "U_NOPROF", UserName = "no@test", Email = "no@test", FullName = "No Profile" });
            db.KhachHangs.AddRange(
                new KhachHang { MaKhachHang = "KH1", UserId = "U_KH1", HoTen = "Khách Một", Email = "kh1@test", SoDienThoai = "0900000001" },
                new KhachHang { MaKhachHang = "KH2", UserId = "U_KH2", HoTen = "Khách Hai", Email = "kh2@test", SoDienThoai = "0900000002" });
            db.KhoHangs.Add(new KhoHang { MaKhoHang = "K01", TenKho = "Kho Hà Nội", SucChuaKho = 100, DienTichKho = 100, TrangThai = "Hoạt động" });

            // KH1 orders: 1 active awaiting fee confirmation, 1 delivered with COD 500k.
            db.DonHangs.AddRange(
                new DonHang
                {
                    MaDonHang = "DH_KH1_01", MaKhachHang = "KH1", TenNguoiNhan = "Người Nhận A", SoDienThoaiNguoiNhan = "0911111111",
                    DiaChiNguoiNhan = "Hà Nội", TrangThaiDonHang = WarehouseRules.Held, TrangThaiXacNhanPhi = "Chờ xác nhận",
                    PhiTamTinh = 30000, PhiChinhThuc = 45000, PhiGiaoHang = 45000, ThoiGianTao = now.AddDays(-1)
                },
                new DonHang
                {
                    MaDonHang = "DH_KH1_02", MaKhachHang = "KH1", TenNguoiNhan = "Người Nhận B", SoDienThoaiNguoiNhan = "0922222222",
                    DiaChiNguoiNhan = "Đà Nẵng", TrangThaiDonHang = OrderStateMachine.GiaoThanhCong, SoTienCOD = 500000,
                    ThoiGianTao = now.AddDays(-4), NgayHoanThanh = now.AddDays(-2)
                },
                // KH2 private order with COD 9,000,000 (must NEVER leak to KH1!).
                new DonHang
                {
                    MaDonHang = "DH_KH2_SECRET", MaKhachHang = "KH2", TenNguoiNhan = "Bí Mật", SoDienThoaiNguoiNhan = "0933333333",
                    DiaChiNguoiNhan = "Cần Thơ", TrangThaiDonHang = OrderStateMachine.DaNhapKho, SoTienCOD = 9000000,
                    ThoiGianTao = now.AddHours(-2)
                });
            db.TonKhos.Add(new TonKho
            {
                MaDonHang = "DH_KH1_01", MaKhoHang = "K01", SoLuongKienHang = 1, KhoiLuongThucTe = 2m,
                TrangThai = WarehouseRules.HoldStock, ThoiGianCapNhat = now.AddHours(-5)
            });
            db.ThanhToans.AddRange(
                new ThanhToan { MaThanhToan = "TT1", MaDonHang = "DH_KH1_02", PhuongThucThanhToan = "COD", CodExpected = 500000, CodCollected = 500000, TrangThaiThanhToan = "Đã thanh toán" },
                new ThanhToan { MaThanhToan = "TT2", MaDonHang = "DH_KH2_SECRET", PhuongThucThanhToan = "COD", CodExpected = 9000000, CodCollected = 0, TrangThaiThanhToan = "Chưa thanh toán" });
            await db.SaveChangesAsync();

            var beforeCounts = (await db.DonHangs.CountAsync(), await db.ThanhToans.CountAsync(), await db.NhatKyHeThongs.CountAsync());
            var service = new CustomerAssistantService(db, new FixedClock(now));

            // 1. Own order by code & latest order
            var rOwn = await service.AskAsync("KH1", "Kiểm tra đơn DH_KH1_01");
            Assert.Equal(CustomerAssistantIntent.OrderDetail, rOwn.Intent);
            Assert.Contains("DH_KH1_01", rOwn.Summary);
            Assert.NotEmpty(rOwn.Evidence);

            var rLatest = await service.AskAsync("KH1", "Đơn hàng gần nhất của tôi đang ở đâu?");
            Assert.Equal(CustomerAssistantIntent.OrderDetail, rLatest.Intent);
            Assert.Contains("DH_KH1_01", rLatest.Summary);

            // 2. IDOR protection: KH1 asking for KH2's order must NOT leak any info!
            var rIdor = await service.AskAsync("KH1", "Kiểm tra đơn DH_KH2_SECRET");
            Assert.Equal(CustomerAssistantIntent.ClarificationNeeded, rIdor.Intent);
            Assert.True(rIdor.IsClarification);
            Assert.DoesNotContain("Bí Mật", rIdor.Summary);
            Assert.DoesNotContain("Cần Thơ", string.Join(" ", rIdor.Highlights));

            // 3. Active orders, Fee/Hold, COD (strictly KH1 = 500,000, not 9,500,000!), Delivery summary
            var rActive = await service.AskAsync("KH1", "Các đơn hàng đang vận chuyển của tôi");
            Assert.Equal(CustomerAssistantIntent.ActiveOrders, rActive.Intent);
            Assert.Contains("1 đơn", rActive.Summary);

            var rFee = await service.AskAsync("KH1", "Có đơn nào đang chờ xác nhận phí hoặc tạm giữ không?");
            Assert.Equal(CustomerAssistantIntent.FeeAndHoldStatus, rFee.Intent);
            Assert.Contains("DH_KH1_01", string.Join(" ", rFee.Highlights));

            var rCod = await service.AskAsync("KH1", "Tổng tiền COD của tôi");
            Assert.Equal(CustomerAssistantIntent.CodSummary, rCod.Intent);
            Assert.Contains("500", rCod.Summary);
            Assert.DoesNotContain("9,000", rCod.Summary);
            Assert.DoesNotContain("9.000", rCod.Summary);

            var rStats = await service.AskAsync("KH1", "Thống kê tỷ lệ giao thành công của tôi");
            Assert.Equal(CustomerAssistantIntent.DeliverySummary, rStats.Intent);
            Assert.Contains("2 đơn", rStats.Summary);

            // 4. Mutation refused
            var rMut = await service.AskAsync("KH1", "Hủy đơn DH_KH1_01 giúp tôi");
            Assert.Equal(CustomerAssistantIntent.MutationRefused, rMut.Intent);
            Assert.True(rMut.IsMutationRefused);

            // 5. Missing customer profile returns Forbid
            var ctrl = new CustomerAssistantController(service, db);
            ctrl.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "U_NOPROF"), new Claim(ClaimTypes.Role, RoleNames.Customer)], "Test"))
                }
            };
            Assert.IsType<ForbidResult>(await ctrl.Index(default));
            Assert.IsType<ForbidResult>(await ctrl.Ask("Đơn gần nhất", default));

            // 6. Database completely unchanged
            var afterCounts = (await db.DonHangs.CountAsync(), await db.ThanhToans.CountAsync(), await db.NhatKyHeThongs.CountAsync());
            Assert.Equal(beforeCounts, afterCounts);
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
