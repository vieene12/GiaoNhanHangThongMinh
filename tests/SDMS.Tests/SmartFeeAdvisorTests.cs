using System;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;
using Xunit;

namespace SDMS.Tests;

public sealed class SmartFeeAdvisorTests
{
    [Theory]
    [InlineData(0.08, 0.1)]
    [InlineData(0.25, 0.25)]
    [InlineData(0.75, 1.0)]
    [InlineData(1.00, 1.0)]
    [InlineData(1.50, 1.5)]
    [InlineData(2.00, 2.0)]
    [InlineData(2.30, 2.5)]
    public void Bracket_ceiling_matches_shipping_fee_schedule(decimal weight, decimal expectedCeiling)
    {
        Assert.Equal(expectedCeiling, SmartFeeAdvisorService.GetCurrentBracketCeilingKg(weight));
    }

    [LocalSqlServerFact]
    public async Task Advisor_detects_bracket_boundary_personal_underdeclaration_and_outliers()
    {
        var server = Environment.GetEnvironmentVariable("SDMS_SQL_TEST_SERVER")!;
        var dbName = "SDMS_FeeAdv_" + Guid.NewGuid().ToString("N")[..12];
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

            var now = new DateTime(2026, 12, 17, 11, 0, 0);
            db.Users.AddRange(
                new ApplicationUser { Id = "U_KH1", UserName = "kh1@test", Email = "kh1@test", FullName = "Khách Chuẩn" },
                new ApplicationUser { Id = "U_KH2", UserName = "kh2@test", Email = "kh2@test", FullName = "Khách Khai Thiếu" });
            db.KhachHangs.AddRange(
                new KhachHang { MaKhachHang = "KH1", UserId = "U_KH1", HoTen = "Khách Chuẩn", Email = "kh1@test", SoDienThoai = "0900000001", DiaChi = "Hà Nội" },
                new KhachHang { MaKhachHang = "KH2", UserId = "U_KH2", HoTen = "Khách Khai Thiếu", Email = "kh2@test", SoDienThoai = "0900000002", DiaChi = "Hà Nội" });

            // KH1: 10 accurate orders (~1.0 kg declared == 1.0 kg actual).
            for (var i = 1; i <= 10; i++)
            {
                db.DonHangs.Add(new DonHang
                {
                    MaDonHang = $"DH1_{i:D2}", MaKhachHang = "KH1", TenNguoiNhan = "A", SoDienThoaiNguoiNhan = "0911111111",
                    TrangThaiDonHang = OrderStateMachine.GiaoThanhCong, ThoiGianTao = now.AddDays(-i),
                    KhoiLuongKhaiBao = 1.0m, KhoiLuongThucTe = 1.0m, PhiTamTinh = 16800, PhiChinhThuc = 16800, PhiGiaoHang = 16800
                });
            }
            // KH2: 6 under-declared orders (1.0 kg declared -> 1.25 kg actual, fee jumped 16,800 -> 25,500).
            for (var i = 1; i <= 6; i++)
            {
                db.DonHangs.Add(new DonHang
                {
                    MaDonHang = $"DH2_{i:D2}", MaKhachHang = "KH2", TenNguoiNhan = "B", SoDienThoaiNguoiNhan = "0922222222",
                    TrangThaiDonHang = OrderStateMachine.GiaoThanhCong, ThoiGianTao = now.AddDays(-i),
                    KhoiLuongKhaiBao = 1.0m, KhoiLuongThucTe = 1.25m, PhiTamTinh = 16800, PhiChinhThuc = 25500, PhiGiaoHang = 25500
                });
            }
            await db.SaveChangesAsync();

            var advisor = new SmartFeeAdvisorService(db);

            // 1. Invalid weight
            var bad = await advisor.AdviseAsync("KH1", "Hà Nội", "Đà Nẵng", 0m);
            Assert.True(bad.IsWeightOutlier);
            Assert.NotEmpty(bad.Warnings);

            // 2. Safe mid-bracket weight for KH1 (0.70 kg) -> Low risk, 0 fee delta.
            var safe = await advisor.AdviseAsync("KH1", "Hà Nội", "Đà Nẵng", 0.70m);
            Assert.Equal("Thấp", safe.RiskLevel);
            Assert.False(safe.IsNearBracketBoundary);
            Assert.Equal(0m, safe.PotentialFeeDelta);
            Assert.Equal(10, safe.SampleSize);

            // 3. Boundary weight for KH1 (1.00 kg) -> warns of jump from 16,800 to 25,500 (+8,700).
            var boundary = await advisor.AdviseAsync("KH1", "Hà Nội", "Đà Nẵng", 1.00m);
            Assert.True(boundary.IsNearBracketBoundary);
            Assert.Equal(16800m, boundary.ProvisionalFee);
            Assert.Equal(25500m, boundary.PotentialAdjustedFee);
            Assert.Equal(8700m, boundary.PotentialFeeDelta);
            Assert.NotEmpty(boundary.Warnings);

            // 4. Chronic under-declarer KH2 (0.90 kg * 1.25 = 1.13 kg -> fee jump, High risk!).
            var under = await advisor.AdviseAsync("KH2", "Hà Nội", "Đà Nẵng", 0.90m);
            Assert.Equal(6, under.SampleSize);
            Assert.Equal(1.250m, under.HistoricalActualToDeclaredRatio);
            Assert.Equal(100.0m, under.HistoricalFeeIncreaseRatePercent);
            Assert.True(under.PotentialFeeDelta > 0);
            Assert.Equal("Cao", under.RiskLevel);

            // 5. Extreme outlier weight (50 kg vs 1.0 kg history) -> Outlier + High risk.
            var outlier = await advisor.AdviseAsync("KH1", "Hà Nội", "Đà Nẵng", 50.0m);
            Assert.True(outlier.IsWeightOutlier);
            Assert.Equal("Cao", outlier.RiskLevel);
            Assert.Contains(outlier.Warnings, w => w.Contains("cao bất thường"));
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
