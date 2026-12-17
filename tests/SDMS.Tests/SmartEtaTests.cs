using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;
using Xunit;

namespace SDMS.Tests;

public sealed class SmartEtaTests
{
    private sealed class FixedClock(DateTime now) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(now, DateTimeKind.Utc));
    }

    [Fact]
    public void Percentile_computes_exact_median_and_p75()
    {
        Assert.Equal(0, SmartEtaService.Percentile([], 0.5));
        Assert.Equal(24, SmartEtaService.Percentile([24], 0.5));
        Assert.Equal(36, SmartEtaService.Percentile([12, 24, 36, 48, 60], 0.5));
        Assert.Equal(48, SmartEtaService.Percentile([12, 24, 36, 48, 60], 0.75));
    }

    [LocalSqlServerFact]
    public async Task SmartEta_adjusts_for_province_history_warehouse_load_paused_and_terminal_states()
    {
        var server = Environment.GetEnvironmentVariable("SDMS_SQL_TEST_SERVER")!;
        var dbName = "SDMS_SmartEta_" + Guid.NewGuid().ToString("N")[..12];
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
            var today = DateOnly.FromDateTime(now);
            db.Users.Add(new ApplicationUser { Id = "U_KH1", UserName = "kh1@test", Email = "kh1@test", FullName = "Khách 1" });
            db.KhachHangs.Add(new KhachHang { MaKhachHang = "KH1", UserId = "U_KH1", HoTen = "Khách 1", Email = "kh1@test", SoDienThoai = "0900000001" });
            db.KhoHangs.AddRange(
                new KhoHang { MaKhoHang = "K_OK", TenKho = "Kho Rảnh", SucChuaKho = 100, DienTichKho = 200, TrangThai = "Hoạt động" },
                new KhoHang { MaKhoHang = "K_FULL", TenKho = "Kho Cao Điểm", SucChuaKho = 10, DienTichKho = 100, TrangThai = "Hoạt động" });

            // 6 historical delivered orders in province "01" (30h to 42h -> median 36h = 1.5 days, P75 = 39h).
            for (var i = 1; i <= 6; i++)
            {
                var created = now.AddDays(-10 - i);
                db.DonHangs.Add(new DonHang
                {
                    MaDonHang = $"DH_H{i:D2}", MaKhachHang = "KH1", TenNguoiNhan = "Nhận", SoDienThoaiNguoiNhan = "0900000002",
                    ProvinceCode = "01", ProvinceName = "Thành phố Hà Nội",
                    TrangThaiDonHang = OrderStateMachine.GiaoThanhCong,
                    ThoiGianTao = created, NgayHoanThanh = created.AddHours(28 + i * 2)
                });
            }

            var ordNormal = new DonHang
            {
                MaDonHang = "DH_OK", MaKhachHang = "KH1", TenNguoiNhan = "A", SoDienThoaiNguoiNhan = "0911111111",
                ProvinceCode = "01", ProvinceName = "Thành phố Hà Nội",
                TrangThaiDonHang = OrderStateMachine.DaNhapKho, ThoiGianTao = now.AddHours(-2)
            };
            var ordHighLoad = new DonHang
            {
                MaDonHang = "DH_FULL", MaKhachHang = "KH1", TenNguoiNhan = "B", SoDienThoaiNguoiNhan = "0922222222",
                ProvinceCode = "01", ProvinceName = "Thành phố Hà Nội",
                TrangThaiDonHang = OrderStateMachine.DaNhapKho, ThoiGianTao = now.AddHours(-2)
            };
            var ordPausedFee = new DonHang
            {
                MaDonHang = "DH_FEE", MaKhachHang = "KH1", TenNguoiNhan = "C", SoDienThoaiNguoiNhan = "0933333333",
                TrangThaiDonHang = OrderStateMachine.DaNhapKho, TrangThaiXacNhanPhi = "Chờ xác nhận", ThoiGianTao = now.AddHours(-2)
            };
            var ordDelivering = new DonHang
            {
                MaDonHang = "DH_DELIV", MaKhachHang = "KH1", TenNguoiNhan = "D", SoDienThoaiNguoiNhan = "0944444444",
                TrangThaiDonHang = OrderStateMachine.DangGiaoHang, ThoiGianTao = now.AddDays(-1)
            };
            var ordDone = new DonHang
            {
                MaDonHang = "DH_DONE", MaKhachHang = "KH1", TenNguoiNhan = "E", SoDienThoaiNguoiNhan = "0955555555",
                TrangThaiDonHang = OrderStateMachine.GiaoThanhCong, ThoiGianTao = now.AddDays(-3), NgayHoanThanh = now.AddDays(-1)
            };

            db.DonHangs.AddRange(ordNormal, ordHighLoad, ordPausedFee, ordDelivering, ordDone);
            db.TonKhos.AddRange(
                new TonKho { MaDonHang = "DH_OK", MaKhoHang = "K_OK", SoLuongKienHang = 2, KhoiLuongThucTe = 1m, TrangThai = "Trong kho", ThoiGianCapNhat = now },
                new TonKho { MaDonHang = "DH_FULL", MaKhoHang = "K_FULL", SoLuongKienHang = 10, KhoiLuongThucTe = 5m, TrangThai = "Trong kho", ThoiGianCapNhat = now });
            await db.SaveChangesAsync();

            var clock = new FixedClock(now);
            var etaService = new SmartEtaService(db, clock);
            var etas = await etaService.EstimateForOrdersAsync([ordNormal, ordHighLoad, ordPausedFee, ordDelivering, ordDone]);

            // Normal warehouse: uses province 01 (6 samples), 1 - 2 days.
            var eOk = etas["DH_OK"];
            Assert.False(eOk.IsPaused);
            Assert.False(eOk.HasHighWarehouseLoad);
            Assert.Equal(6, eOk.SampleSize);
            Assert.Equal(today.AddDays(1), eOk.EarliestDate);
            Assert.Equal(today.AddDays(2), eOk.LatestDate);

            // Overloaded warehouse (10/10 = 100%): adds +1 day buffer -> 2 - 3 days.
            var eFull = etas["DH_FULL"];
            Assert.True(eFull.HasHighWarehouseLoad);
            Assert.Equal(today.AddDays(2), eFull.EarliestDate);
            Assert.Equal(today.AddDays(3), eFull.LatestDate);
            Assert.Contains("cao điểm", eFull.Basis);

            // Paused due to pending fee confirmation.
            Assert.True(etas["DH_FEE"].IsPaused);
            Assert.Null(etas["DH_FEE"].EarliestDate);

            // Out for delivery -> Trong ngày - 1 ngày.
            Assert.Equal(today, etas["DH_DELIV"].EarliestDate);
            Assert.Equal(today.AddDays(1), etas["DH_DELIV"].LatestDate);

            // Terminal order.
            Assert.True(etas["DH_DONE"].IsTerminal);

            // Integrated with CustomerAssistantService: active order answer includes SmartEtaService evidence.
            var assistant = new CustomerAssistantService(db, clock);
            var ans = await assistant.AskAsync("KH1", "Kiểm tra đơn DH_FULL");
            Assert.Contains(ans.Evidence, e => e.Source == "SmartEtaService");
            Assert.Contains("cao điểm", string.Join(" ", ans.Highlights));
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
