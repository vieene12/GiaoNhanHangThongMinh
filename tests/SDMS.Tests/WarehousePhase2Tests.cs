#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;
using Xunit;
using Xunit.Abstractions;

namespace SDMS.Tests;

public class WarehousePhase2Tests(ITestOutputHelper output)
{
    [Fact]
    public void Warehouse_state_transitions_keep_holds_and_counter_returns_out_of_customer_delivery()
    {
        Assert.True(OrderStateMachine.CanTransition(OrderStateMachine.MoiTao, WarehouseRules.Refused));
        Assert.True(OrderStateMachine.CanTransition(OrderStateMachine.ChoShipperNhan, WarehouseRules.Held));
        Assert.True(OrderStateMachine.CanTransition(WarehouseRules.Held, OrderStateMachine.DaNhapKho));
        Assert.True(OrderStateMachine.CanTransition(WarehouseRules.AwaitingSender, WarehouseRules.Returned));
        Assert.False(OrderStateMachine.CanTransition(WarehouseRules.Held, OrderStateMachine.GiaoThanhCong));
        Assert.False(OrderStateMachine.CanTransition(WarehouseRules.Returned, OrderStateMachine.DaPhanCong));
    }
    [Fact]
    public void Small_weight_fee_thresholds_are_unchanged()
    {
        foreach (var (kg, fee) in new[] { (0.1m,8000m), (0.25m,9600m), (0.5m,13200m), (1m,16800m), (1.5m,25500m), (2m,30000m) })
            Assert.Equal(fee, ShippingFeeService.Calculate("", "", kg));
    }

    [Fact]
    public async Task Declared_weight_cannot_be_rounded_silently_after_fee_calculation()
    {
        var controller = new SDMS.Controllers.CustomerController(null!);
        var result = await controller.CreateOrder(new DonHang(), new System.Collections.Generic.List<SDMS.Controllers.ManualItemInput>
            { new() { TenHangHoa = "Test", KhoiLuong = 1.001m, SoLuong = 1 } });
        Assert.IsType<Microsoft.AspNetCore.Mvc.BadRequestObjectResult>(result);
    }
    [Theory]
    [InlineData("TP. Hồ Chí Minh", "Hà Nội", 3, 35000)]
    [InlineData("TP. Hồ Chí Minh", "Đà Nẵng", 3, 33900)]
    [InlineData("Hà Nội", "Hải Phòng", 3, 32800)]
    [InlineData("Hà Nội, Việt Nam", "TP. Hồ Chí Minh", 3, 35000)]
    [InlineData("TP. Hồ Chí Minh", "Đà Nẵng, Việt Nam", 3, 33900)]
    [InlineData("", "", 1, 16800)]
    [InlineData("", "", 2, 30000)]
    [InlineData("", "", 100, 304400)]
    [InlineData("", "", 101, 305700)]
    public void Server_fee_preserves_existing_formula(string sender, string receiver, decimal kg, decimal fee)
        => Assert.Equal(fee, ShippingFeeService.Calculate(sender, receiver, kg));

    [Fact]
    public void Export_gate_preserves_legacy_but_blocks_pending_declined_uninspected_and_prohibited()
    {
        Assert.True(WarehouseRules.CanExport(new DonHang()));
        foreach (var state in new[] { WarehouseRules.AwaitingInspection, WarehouseRules.AwaitingApproval, WarehouseRules.Declined })
            Assert.False(WarehouseRules.CanExport(new DonHang { TrangThaiXacNhanPhi = state, PhiChinhThuc = 30000 }));
        Assert.False(WarehouseRules.CanExport(new DonHang { MaPhanLoaiHang = WarehouseRules.Prohibited }));
        Assert.True(WarehouseRules.CanExport(new DonHang { TrangThaiXacNhanPhi = WarehouseRules.Accepted, PhiChinhThuc = 30000 }));
    }

    [LocalSqlServerFact]
    public async Task Inspection_fee_custody_exceptions_transactions_and_concurrency_on_sql_server()
    {
        var server = Environment.GetEnvironmentVariable("SDMS_SQL_TEST_SERVER");
        Assert.Equal(@".\SQLEXPRESS", server);
        var name = "SDMS_Phase2_Test_" + Guid.NewGuid().ToString("N")[..10];
        var conn = new SqlConnectionStringBuilder { DataSource = server, InitialCatalog = "master", IntegratedSecurity = true, TrustServerCertificate = true };
        await using (var master = new SqlConnection(conn.ConnectionString))
        {
            await master.OpenAsync(); await using var cmd = master.CreateCommand(); cmd.CommandText = $"CREATE DATABASE [{name}]";
            await cmd.ExecuteNonQueryAsync();
            LocalSqlServerFactAttribute.RecordDatabase(name);
        }
        conn.InitialCatalog = name;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(conn.ConnectionString).Options;
        ApplicationDbContext Open() => new(options);
        output.WriteLine("Dedicated database retained: " + name);
        await using (var db = Open())
        {
            await db.GetService<IMigrator>().MigrateAsync("20261207063047_MergeShipperRolesAndSeparateDeliveryHandover");
            db.Users.Add(new ApplicationUser { Id = "CUSTOMER", UserName = "customer", FullName = "Customer" });
            db.KhachHangs.Add(new KhachHang { MaKhachHang = "C", UserId = "CUSTOMER", HoTen = "Test", SoDienThoai = "0900000011", DiaChi = "TP. Hồ Chí Minh" });
            db.NhanViens.Add(new NhanVien { MaNhanVien = "ADMIN", ChucVu = RoleNames.Admin, HoTen = "Admin", TrangThaiLamViec = "Đang làm việc", NgaySinh = new DateTime(1990,1,1) });
            db.KhoHangs.Add(new KhoHang { MaKhoHang = "K", TenKho = "Test warehouse", TrangThai = "Hoạt động" });
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlRawAsync("INSERT INTO DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,AddressDetail,TongKhoiLuong,PhiGiaoHang,SoTienCOD,TrangThaiDonHang,ThoiGianTao) VALUES ('HIST','C','Recipient','0900000002','Test',1,12345,50000,N'Giao hàng thành công',GETDATE())");
            await db.Database.MigrateAsync();
            var old = (await db.DonHangs.FindAsync("HIST"))!;
            Assert.Equal(12345, old.PhiGiaoHang); Assert.Null(old.PhiTamTinh); Assert.Null(old.PhiChinhThuc); Assert.Null(old.KhoiLuongThucTe);
            Assert.Equal(7, await db.NhomHangs.CountAsync(n => n.MaNhomHang.StartsWith("XL_")));
        }
        async Task<string> NewOrder(decimal declared = 1)
        {
            await using var db = Open(); var id = "O" + Guid.NewGuid().ToString("N")[..12];
            var estimate = ShippingFeeService.Calculate("TP. Hồ Chí Minh", "TP. Hồ Chí Minh", declared);
            db.DonHangs.Add(new DonHang { MaDonHang = id, MaKhachHang = "C", TenNguoiNhan = "Test recipient", SoDienThoaiNguoiNhan = "0900000002",
                AddressDetail = "Test", DiaChiNguoiNhan = "TP. Hồ Chí Minh", TongKhoiLuong = declared, KhoiLuongKhaiBao = declared,
                PhiGiaoHang = estimate, PhiTamTinh = estimate, TrangThaiXacNhanPhi = WarehouseRules.AwaitingInspection });
            await db.SaveChangesAsync(); return id;
        }
        InspectionInput Input(string id, decimal kg = 3, string result = WarehouseRules.Pass, int version = 0) => new()
        { MaDonHang = id, MaKhoHang = "K", ViTri = "Shelf", MaPhanLoaiHang = "XL_THUONG", SoKien = 2, KhoiLuong = kg,
            KetQua = result, BaoBi = "Nguyên vẹn", TinhTrang = "Bình thường", GhiChu = "Test inspection", PhienBan = version };
        async Task<string?> Inspect(InspectionInput input, string actor = "ADMIN") { await using var db = Open(); return await new WarehouseInspectionService(db).InspectAsync(input, actor); }
        async Task<string?> Decide(string id, bool accept, int revision = 1, string actor = "CUSTOMER")
        { await using var db = Open(); return await new WarehouseInspectionService(db).DecideFeeAsync(id, actor, revision, accept); }

        var increase = await NewOrder();
        Assert.NotNull(await Inspect(Input(increase), "WRONG"));
        Assert.Null(await Inspect(Input(increase)));
        Assert.Null(await Inspect(Input(increase)));
        await using (var db = Open())
        {
            var order = (await db.DonHangs.FindAsync(increase))!;
            Assert.Equal(1, await db.GoodsInspections.CountAsync(i => i.MaDonHang == increase));
            Assert.Equal(1, await db.NhapKhos.CountAsync(n => n.MaDonHang == increase));
            Assert.Equal(WarehouseRules.AwaitingApproval, order.TrangThaiXacNhanPhi); Assert.False(WarehouseRules.CanExport(order));
            Assert.Equal(32800, order.PhiChinhThuc); Assert.Equal(16800, order.PhiTamTinh); Assert.Equal(1, order.KhoiLuongKhaiBao);
            Assert.Contains("SDMS-existing-v1", order.CanCuTinhPhi);
        }
        Assert.NotNull(await Decide(increase, true, 0)); Assert.NotNull(await Decide(increase, true, actor: "WRONG"));
        Assert.Null(await Decide(increase, true)); Assert.Null(await Decide(increase, true)); Assert.NotNull(await Decide(increase, false));
        await using (var db = Open()) Assert.Equal(1, await db.NhatKyHeThongs.CountAsync(n => n.UserId == "CUSTOMER" && n.DuLieuTacDong!.StartsWith(increase)));

        var decrease = await NewOrder(3);
        Assert.Null(await Inspect(Input(decrease, 1)));
        await using (var db = Open())
        { var o = (await db.DonHangs.FindAsync(decrease))!; Assert.Equal(WarehouseRules.NotRequired, o.TrangThaiXacNhanPhi); Assert.True(WarehouseRules.CanExport(o)); Assert.Equal(16800, o.PhiGiaoHang); }

        var legacyPending = await NewOrder();
        await using (var db = Open())
        {
            var o = (await db.DonHangs.FindAsync(legacyPending))!;
            o.PhiTamTinh = null; o.PhiGiaoHang = 12345; o.TrangThaiXacNhanPhi = null;
            await db.SaveChangesAsync();
        }
        Assert.Null(await Inspect(Input(legacyPending)));
        await using (var db = Open())
        {
            var o = (await db.DonHangs.FindAsync(legacyPending))!;
            Assert.Equal(12345, o.PhiGiaoHang); Assert.Equal(12345, o.PhiChinhThuc);
            Assert.Null(o.PhiTamTinh); Assert.Contains("Legacy-fee-unchanged", o.CanCuTinhPhi);
        }

        var declined = await NewOrder(); Assert.Null(await Inspect(Input(declined))); Assert.Null(await Decide(declined, false));
        await using (var db = Open())
        {
            var o = (await db.DonHangs.FindAsync(declined))!; Assert.Equal(WarehouseRules.AwaitingSender, o.TrangThaiDonHang);
            Assert.Equal(WarehouseRules.HoldStock, (await db.TonKhos.SingleAsync(t => t.MaDonHang == declined)).TrangThai);
            var svc = new WarehouseInspectionService(db);
            Assert.NotNull(await svc.ReturnAtCounterAsync(declined, "ADMIN", 1, "Sender receipt"));
            Assert.Null(await svc.ReturnAtCounterAsync(declined, "ADMIN", 2, "Sender receipt"));
            Assert.Null(await svc.ReturnAtCounterAsync(declined, "ADMIN", 2, "Sender receipt"));
            Assert.Equal(1, await db.XuatKhos.CountAsync(x => x.MaDonHang == declined));
        }

        var refused = await NewOrder(); var rejected = Input(refused, result: WarehouseRules.Reject); rejected.DaGiuHang = false; rejected.SoKien = 0; rejected.KhoiLuong = 0;
        Assert.Null(await Inspect(rejected));
        await using (var db = Open()) { Assert.False(await db.TonKhos.AnyAsync(t => t.MaDonHang == refused)); Assert.False(await db.NhapKhos.AnyAsync(t => t.MaDonHang == refused)); }
        var held = await NewOrder(); Assert.Null(await Inspect(Input(held, result: WarehouseRules.Hold)));
        var release = Input(held, version: 1); release.GhiChu = ""; Assert.NotNull(await Inspect(release));
        release.GhiChu = "Admin verified packaging replacement"; Assert.Null(await Inspect(release));
        var prohibited = await NewOrder(); var bad = Input(prohibited); bad.MaPhanLoaiHang = WarehouseRules.Prohibited; Assert.NotNull(await Inspect(bad));
        bad.KetQua = WarehouseRules.Reject; Assert.Null(await Inspect(bad));
        var fragile = await NewOrder(); var fragileInput = Input(fragile); fragileInput.MaPhanLoaiHang = "XL_DEVO";
        Assert.NotNull(await Inspect(fragileInput)); fragileInput.LuuYXuLy = "Không xếp chồng"; Assert.Null(await Inspect(fragileInput));

        var race = await NewOrder(); var results = await Task.WhenAll(Inspect(Input(race)), Inspect(Input(race)));
        Assert.Contains(results, r => r == null);
        await using (var db = Open()) { Assert.Equal(1, await db.GoodsInspections.CountAsync(i => i.MaDonHang == race)); Assert.Equal(1, await db.NhapKhos.CountAsync(i => i.MaDonHang == race)); }
        var choices = await Task.WhenAll(Decide(race, true), Decide(race, false)); Assert.Equal(1, choices.Count(r => r == null));

        var returnRace = await NewOrder(); Assert.Null(await Inspect(Input(returnRace))); Assert.Null(await Decide(returnRace, false));
        async Task<string?> ReturnOnce()
        {
            await using var db = Open();
            return await new WarehouseInspectionService(db).ReturnAtCounterAsync(returnRace, "ADMIN", 2, "Sender receipt");
        }
        var returns = await Task.WhenAll(ReturnOnce(), ReturnOnce()); Assert.Contains(returns, r => r == null);
        await using (var db = Open()) Assert.Equal(1, await db.XuatKhos.CountAsync(x => x.MaDonHang == returnRace));

        var rollback = await NewOrder();
        await using (var db = Open())
        {
            (await db.DonHangs.FindAsync(rollback))!.PhienBanPhi = 999998;
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE KiemDinhHang ADD CONSTRAINT CK_TestRollback CHECK (PhienBan < 999999)");
        }
        Assert.NotNull(await Inspect(Input(rollback, version: 999998)));
        await using (var db = Open())
        {
            Assert.False(await db.TonKhos.AnyAsync(t => t.MaDonHang == rollback)); Assert.False(await db.NhapKhos.AnyAsync(t => t.MaDonHang == rollback));
            Assert.False(await db.GoodsInspections.AnyAsync(i => i.MaDonHang == rollback)); Assert.Equal(999998, (await db.DonHangs.FindAsync(rollback))!.PhienBanPhi);
            await db.Database.ExecuteSqlRawAsync("DBCC CHECKCONSTRAINTS WITH ALL_CONSTRAINTS");
        }
        output.WriteLine("PASS: migration history, fee thresholds, approval ownership/revisions, holds/refusal, prohibited/fragile handling, manual counter return, audit, duplicate requests, concurrent inspections/decisions and forced SQL rollback.");
        var longAddress = await NewOrder();
        await using (var db = Open())
        {
            (await db.KhachHangs.FindAsync("C"))!.DiaChi = new string('Đ', 255);
            (await db.DonHangs.FindAsync(longAddress))!.DiaChiNguoiNhan = new string('Đ', 255);
            await db.SaveChangesAsync();
        }
        Assert.Null(await Inspect(Input(longAddress)));
        await using (var db = Open()) Assert.True((await db.DonHangs.FindAsync(longAddress))!.CanCuTinhPhi!.Length <= 2000);
    }
}
