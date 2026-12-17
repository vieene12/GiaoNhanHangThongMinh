using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;
using Xunit;

namespace SDMS.Tests;

public sealed class CustomerInsightsTests
{
    private sealed class FixedClock(DateTime now) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(now, DateTimeKind.Utc));
    }

    [Fact]
    public void Risk_evaluator_scores_low_and_high_risk_orders_accurately()
    {
        var provRates = new Dictionary<string, decimal> { ["79"] = 22.0m, ["01"] = 5.0m };

        var safe = new DonHang
        {
            MaDonHang = "DH_SAFE", ProvinceCode = "01", TrangThaiDonHang = OrderStateMachine.DaNhapKho,
            SoLanGiaoKhach = 0, SoTienCOD = 200_000m, AddressDetail = "25 Nguyễn Trãi, Thanh Xuân", DeliveryNote = "Giao giờ hành chính"
        };
        var safeHint = CustomerInsightsService.EvaluateSingleRisk(safe, provRates);
        Assert.Equal("Thấp", safeHint.RiskLevel);
        Assert.Empty(safeHint.Reasons);

        var risky = new DonHang
        {
            MaDonHang = "DH_RISK", ProvinceCode = "79", TrangThaiDonHang = OrderStateMachine.DaNhapKho,
            SoLanGiaoKhach = 1, SoTienCOD = 2_000_000m, AddressDetail = "12 ABC", DeliveryNote = null
        };
        var riskyHint = CustomerInsightsService.EvaluateSingleRisk(risky, provRates);
        Assert.Equal("Cao", riskyHint.RiskLevel);
        Assert.True(riskyHint.RiskScore >= 50);
        Assert.Equal(22.0m, riskyHint.ProvinceFailureRatePercent);
        Assert.True(riskyHint.Reasons.Count >= 3);
    }

    [LocalSqlServerFact]
    public async Task Customer_insights_computes_exact_stats_isolates_customer_and_flags_risky_orders()
    {
        var server = Environment.GetEnvironmentVariable("SDMS_SQL_TEST_SERVER")!;
        var dbName = "SDMS_CustIns_" + Guid.NewGuid().ToString("N")[..12];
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

            var now = new DateTime(2026, 12, 17, 12, 0, 0);
            db.Users.AddRange(
                new ApplicationUser { Id = "U_KH1", UserName = "kh1@test", Email = "kh1@test", FullName = "Shop A" },
                new ApplicationUser { Id = "U_KH2", UserName = "kh2@test", Email = "kh2@test", FullName = "Shop B" });
            db.KhachHangs.AddRange(
                new KhachHang { MaKhachHang = "KH1", UserId = "U_KH1", HoTen = "Shop A", Email = "kh1@test", SoDienThoai = "0900000001" },
                new KhachHang { MaKhachHang = "KH2", UserId = "U_KH2", HoTen = "Shop B", Email = "kh2@test", SoDienThoai = "0900000002" });

            // KH1: 2 delivered (24h & 48h -> avg 36h), 1 returned, 1 active risky (COD 1.5M + SoLanGiaoKhach=1).
            db.DonHangs.AddRange(
                new DonHang
                {
                    MaDonHang = "DH1_OK1", MaKhachHang = "KH1", TenNguoiNhan = "A", SoDienThoaiNguoiNhan = "0911111111",
                    ProvinceCode = "01", ProvinceName = "Thành phố Hà Nội", TrangThaiDonHang = OrderStateMachine.GiaoThanhCong,
                    ThoiGianTao = now.AddDays(-5), NgayHoanThanh = now.AddDays(-4), PhiTamTinh = 16800, PhiChinhThuc = 25500, PhiGiaoHang = 25500, SoTienCOD = 300000
                },
                new DonHang
                {
                    MaDonHang = "DH1_OK2", MaKhachHang = "KH1", TenNguoiNhan = "B", SoDienThoaiNguoiNhan = "0911111112",
                    ProvinceCode = "01", ProvinceName = "Thành phố Hà Nội", TrangThaiDonHang = OrderStateMachine.GiaoThanhCong,
                    ThoiGianTao = now.AddDays(-6), NgayHoanThanh = now.AddDays(-4), PhiTamTinh = 16800, PhiChinhThuc = 16800, PhiGiaoHang = 16800, SoLanGiaoKhach = 2
                },
                new DonHang
                {
                    MaDonHang = "DH1_RET", MaKhachHang = "KH1", TenNguoiNhan = "C", SoDienThoaiNguoiNhan = "0911111113",
                    ProvinceCode = "79", ProvinceName = "Thành phố Hồ Chí Minh", TrangThaiDonHang = DeliveryTaskKind.Returned,
                    ThoiGianTao = now.AddDays(-7), PhiTamTinh = 30000, PhiGiaoHang = 30000
                },
                new DonHang
                {
                    MaDonHang = "DH1_ACT", MaKhachHang = "KH1", TenNguoiNhan = "D", SoDienThoaiNguoiNhan = "0911111114",
                    ProvinceCode = "79", ProvinceName = "Thành phố Hồ Chí Minh", TrangThaiDonHang = OrderStateMachine.DaNhapKho,
                    ThoiGianTao = now.AddDays(-1), PhiTamTinh = 25500, PhiGiaoHang = 25500, SoTienCOD = 1_500_000m, SoLanGiaoKhach = 1
                },
                // KH2 private order (must never appear in KH1 insights!).
                new DonHang
                {
                    MaDonHang = "DH2_PRIV", MaKhachHang = "KH2", TenNguoiNhan = "Secret", SoDienThoaiNguoiNhan = "0999999999",
                    ProvinceCode = "48", ProvinceName = "Thành phố Đà Nẵng", TrangThaiDonHang = OrderStateMachine.GiaoThanhCong,
                    ThoiGianTao = now.AddDays(-3), NgayHoanThanh = now.AddDays(-2), PhiGiaoHang = 99000, SoTienCOD = 8_000_000m
                });
            db.ThanhToans.AddRange(
                new ThanhToan { MaThanhToan = "TT1", MaDonHang = "DH1_OK1", PhuongThucThanhToan = "COD", CodExpected = 300000, CodCollected = 300000, TrangThaiThanhToan = "Đã thanh toán" },
                new ThanhToan { MaThanhToan = "TT2", MaDonHang = "DH1_ACT", PhuongThucThanhToan = "COD", CodExpected = 1_500_000m, CodCollected = 0, TrangThaiThanhToan = "Chưa thanh toán" },
                new ThanhToan { MaThanhToan = "TT3", MaDonHang = "DH2_PRIV", PhuongThucThanhToan = "COD", CodExpected = 8_000_000m, CodCollected = 8_000_000m, TrangThaiThanhToan = "Đã thanh toán" });
            await db.SaveChangesAsync();

            var service = new CustomerInsightsService(db, new FixedClock(now));
            var dto = await service.GetInsightsAsync("KH1", "Shop A");

            Assert.Equal(4, dto.TotalOrders);
            Assert.Equal(2, dto.DeliveredOrders);
            Assert.Equal(1, dto.ReturnedOrders);
            Assert.Equal(1, dto.ActiveOrders);
            Assert.Equal(1, dto.RedeliveredOrders);
            Assert.Equal(66.7m, dto.SuccessRate);
            Assert.Equal(33.3m, dto.ReturnRate);
            Assert.Equal(36.0m, dto.AvgDeliveryHours);
            Assert.Equal(1, dto.FeeIncreasedOrders);
            Assert.Equal(1_800_000m, dto.TotalCodExpected);
            Assert.Equal(300_000m, dto.TotalCodCollected);
            Assert.Equal(1_500_000m, dto.TotalCodRemaining);

            // Strict isolation: Đà Nẵng (KH2) must not be present.
            Assert.DoesNotContain(dto.TopProvinces, p => p.ProvinceName.Contains("Đà Nẵng"));
            Assert.Contains(dto.TopProvinces, p => p.ProvinceName == "Thành phố Hà Nội" && p.TotalOrders == 2);

            // Feature 5 risky active order flagged.
            var risky = Assert.Single(dto.RiskyActiveOrders);
            Assert.Equal("DH1_ACT", risky.OrderId);
            Assert.Equal("Cao", risky.RiskLevel);
            Assert.NotEmpty(dto.OptimizationTips);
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
