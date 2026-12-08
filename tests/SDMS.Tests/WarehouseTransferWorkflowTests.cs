using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using SDMS.Controllers;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;
using Xunit;

namespace SDMS.Tests;

public class WarehouseTransferWorkflowTests
{
    private sealed class TestTempDataProvider : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    public async Task All_count_endpoints_reject_missing_negative_or_binding_errors_before_database_access(int? count, bool bindingError)
    {
        using var context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=ModelOnly;Integrated Security=true;TrustServerCertificate=true").Options);
        var carrier = new InterWarehouseController(context)
        {
            TempData = new TempDataDictionary(new DefaultHttpContext(), new TestTempDataProvider())
        };
        var warehouse = new WarehouseController(context, new DeliveryHandoverService(context, new DeliveryShiftService(context)), OperationalTestFactory.Operations(context))
        {
            TempData = new TempDataDictionary(new DefaultHttpContext(), new TestTempDataProvider())
        };
        if (bindingError)
        {
            carrier.ModelState.AddModelError("soKienThucNhan", "Invalid integer");
            warehouse.ModelState.AddModelError("soKienThucNhan", "Invalid integer");
        }
        Assert.IsType<RedirectToActionResult>(await carrier.AcceptTransfer("D1", count, null));
        Assert.NotNull(carrier.TempData["Error"]);
        Assert.IsType<RedirectToActionResult>(await carrier.ConfirmHandover("D1", count, null));
        Assert.IsType<RedirectToActionResult>(await warehouse.ConfirmTransferReceipt("D1", "A1", count, null));
        Assert.NotNull(warehouse.TempData["ErrorMessage"]);
        Assert.Empty(context.ChangeTracker.Entries());
    }

    private static LenhChuyenKho Transfer() => new()
    {
        MaLenhChuyen = "L1", MaDonHang = "D1", SoKienXuat = 10,
        TrangThai = WarehouseTransferState.WaitingForCarrierPickup,
        DonHang = new DonHang { TrangThaiDonHang = OrderStateMachine.DangChuyenKho }
    };

    private static LenhChuyenKho AtStage(string stage)
    {
        var transfer = Transfer();
        if (stage != TransferDiscrepancyStage.Pickup)
            Assert.Null(WarehouseTransferWorkflow.ConfirmCount(transfer, TransferDiscrepancyStage.Pickup, 10, null));
        if (stage == TransferDiscrepancyStage.DestinationReceipt)
            Assert.Null(WarehouseTransferWorkflow.ConfirmCount(transfer, TransferDiscrepancyStage.Handover, 10, null));
        return transfer;
    }

    [Fact]
    public void Three_steps_keep_independent_history_and_resume_at_correct_stage()
    {
        var transfer = Transfer();
        Assert.Null(WarehouseTransferWorkflow.ConfirmCount(transfer, TransferDiscrepancyStage.Pickup, 8, "Thiếu lúc nhận"));
        var pickup = Assert.Single(transfer.SaiLechBanGiaos);
        Assert.Equal(10, pickup.SoKienDuKien);
        Assert.Equal(8, transfer.SoKienShipperNhan);
        Assert.Equal(WarehouseTransferState.AwaitingDiscrepancyResolution, transfer.TrangThai);
        Assert.NotNull(WarehouseTransferWorkflow.ConfirmCount(transfer, TransferDiscrepancyStage.Handover, 8, null));
        Assert.Null(transfer.SoKienBanGiaoThucTe);
        Assert.Null(WarehouseTransferWorkflow.ResolveDiscrepancy(transfer, pickup, "ADMIN", "Đã kiểm tra số kiện nhận"));
        Assert.Equal(WarehouseTransferState.InTransit, transfer.TrangThai);

        Assert.Null(WarehouseTransferWorkflow.ConfirmCount(transfer, TransferDiscrepancyStage.Handover, 9, "Thừa khi bàn giao"));
        var handover = transfer.SaiLechBanGiaos.Single(s => s.GiaiDoan == TransferDiscrepancyStage.Handover);
        Assert.Equal(8, handover.SoKienDuKien);
        Assert.Equal(1, handover.ChenhLech);
        Assert.Null(WarehouseTransferWorkflow.ResolveDiscrepancy(transfer, handover, "ADMIN", "Xác nhận số bàn giao"));
        Assert.Equal(WarehouseTransferState.WaitingForDestinationReceipt, transfer.TrangThai);

        Assert.Null(WarehouseTransferWorkflow.ConfirmCount(transfer, TransferDiscrepancyStage.DestinationReceipt, 7, "Kho đích kiểm đếm thiếu"));
        var destination = transfer.SaiLechBanGiaos.Single(s => s.GiaiDoan == TransferDiscrepancyStage.DestinationReceipt);
        Assert.Equal(9, destination.SoKienDuKien);
        Assert.Equal(-2, destination.ChenhLech);
        Assert.Null(transfer.ThoiGianNhapKhoDich);
        Assert.Empty(transfer.DonHang!.TonKhos);
        Assert.Equal(OrderStateMachine.DangChuyenKho, transfer.DonHang.TrangThaiDonHang);
        Assert.Null(WarehouseTransferWorkflow.ResolveDiscrepancy(transfer, destination, "ADMIN", "Duyệt số thực nhận"));
        Assert.Equal(WarehouseTransferState.WaitingForDestinationReceipt, transfer.TrangThai);

        Assert.NotNull(WarehouseTransferWorkflow.ConfirmCount(transfer, TransferDiscrepancyStage.DestinationReceipt, 6, "Không được ghi đè"));
        Assert.Equal(7, transfer.SoKienNhapKhoThucTe);
        Assert.Null(WarehouseTransferWorkflow.ConfirmCount(transfer, TransferDiscrepancyStage.DestinationReceipt, 7, null));
        Assert.Equal(3, transfer.SaiLechBanGiaos.Count);
        Assert.All(transfer.SaiLechBanGiaos, s => Assert.Equal(WarehouseTransferWorkflow.Resolved, s.TrangThai));
        Assert.Equal("Thiếu lúc nhận", pickup.MoTa);
        Assert.Equal(10, transfer.SoKienXuat);
        Assert.Equal(8, transfer.SoKienShipperNhan);
        Assert.Equal(9, transfer.SoKienBanGiaoThucTe);
        Assert.Equal(7, transfer.SoKienNhapKhoThucTe);
    }

    [Theory]
    [InlineData(TransferDiscrepancyStage.Pickup)]
    [InlineData(TransferDiscrepancyStage.Handover)]
    [InlineData(TransferDiscrepancyStage.DestinationReceipt)]
    public void Equal_counts_do_not_create_discrepancy(string stage)
    {
        var transfer = AtStage(stage);
        Assert.Null(WarehouseTransferWorkflow.ConfirmCount(transfer, stage, 10, null));
        Assert.Empty(transfer.SaiLechBanGiaos);
        Assert.NotEqual(WarehouseTransferState.AwaitingDiscrepancyResolution, transfer.TrangThai);
    }

    [Theory]
    [InlineData(TransferDiscrepancyStage.Pickup, 0)]
    [InlineData(TransferDiscrepancyStage.Pickup, 8)]
    [InlineData(TransferDiscrepancyStage.Pickup, 12)]
    [InlineData(TransferDiscrepancyStage.Handover, 0)]
    [InlineData(TransferDiscrepancyStage.Handover, 8)]
    [InlineData(TransferDiscrepancyStage.Handover, 12)]
    [InlineData(TransferDiscrepancyStage.DestinationReceipt, 0)]
    [InlineData(TransferDiscrepancyStage.DestinationReceipt, 8)]
    [InlineData(TransferDiscrepancyStage.DestinationReceipt, 12)]
    public void Discrepancy_requires_description_before_changing_anything(string stage, int actual)
    {
        var transfer = AtStage(stage);
        var before = transfer.TrangThai;
        Assert.NotNull(WarehouseTransferWorkflow.ConfirmCount(transfer, stage, actual, " "));
        Assert.Equal(before, transfer.TrangThai);
        Assert.Empty(transfer.SaiLechBanGiaos);
        Assert.Null(transfer.SoKienNhapKhoThucTe);
    }

    [Theory]
    [InlineData(TransferDiscrepancyStage.Pickup)]
    [InlineData(TransferDiscrepancyStage.Handover)]
    [InlineData(TransferDiscrepancyStage.DestinationReceipt)]
    public void Zero_count_ends_as_total_loss_only_after_admin_resolves(string stage)
    {
        var transfer = AtStage(stage);
        Assert.Null(WarehouseTransferWorkflow.ConfirmCount(transfer, stage, 0, "Không nhận được kiện nào"));
        Assert.Equal(WarehouseTransferState.AwaitingDiscrepancyResolution, transfer.TrangThai);
        Assert.Equal(OrderStateMachine.DangChuyenKho, transfer.DonHang!.TrangThaiDonHang);
        Assert.Null(WarehouseTransferWorkflow.ResolveDiscrepancy(transfer, Assert.Single(transfer.SaiLechBanGiaos), "ADMIN", "Xác nhận sự cố"));
        Assert.Equal(WarehouseTransferState.CompletedWithLoss, transfer.TrangThai);
        Assert.Equal(OrderStateMachine.SuCoChuyenKho, transfer.DonHang.TrangThaiDonHang);
        Assert.DoesNotContain(transfer.TrangThai, WarehouseTransferState.ActiveStates);
        Assert.Empty(transfer.DonHang.TonKhos);
    }

    [Theory]
    [InlineData(-1, "Mô tả")]
    [InlineData(8, null)]
    public void Invalid_count_or_missing_description_is_rejected(int actual, string description)
    {
        var transfer = Transfer();
        Assert.NotNull(WarehouseTransferWorkflow.ConfirmCount(transfer, TransferDiscrepancyStage.Pickup, actual, description));
        Assert.Null(transfer.SoKienShipperNhan);
        Assert.Null(transfer.ThoiGianNhanVanChuyen);
        Assert.Empty(transfer.SaiLechBanGiaos);
    }

    [Fact]
    public void No_stage_skipping_no_missing_baseline_and_no_double_resolution()
    {
        var transfer = Transfer();
        Assert.NotNull(WarehouseTransferWorkflow.ConfirmCount(transfer, TransferDiscrepancyStage.Handover, 10, null));
        Assert.NotNull(WarehouseTransferWorkflow.ConfirmCount(transfer, TransferDiscrepancyStage.DestinationReceipt, 10, null));
        transfer.SoKienXuat = null;
        Assert.NotNull(WarehouseTransferWorkflow.ConfirmCount(transfer, TransferDiscrepancyStage.Pickup, 10, null));
        transfer.SoKienXuat = 10;
        Assert.Null(WarehouseTransferWorkflow.ConfirmCount(transfer, TransferDiscrepancyStage.Pickup, 8, "Thiếu"));
        var discrepancy = Assert.Single(transfer.SaiLechBanGiaos);
        Assert.NotNull(WarehouseTransferWorkflow.ResolveDiscrepancy(transfer, discrepancy, "ADMIN", " "));
        transfer.SoKienShipperNhan = 7;
        Assert.NotNull(WarehouseTransferWorkflow.ResolveDiscrepancy(transfer, discrepancy, "ADMIN", "Duyệt"));
        Assert.Equal(WarehouseTransferWorkflow.Pending, discrepancy.TrangThai);
        transfer.SoKienShipperNhan = 8;
        Assert.Null(WarehouseTransferWorkflow.ResolveDiscrepancy(transfer, discrepancy, "ADMIN", "Duyệt"));
        Assert.NotNull(WarehouseTransferWorkflow.ResolveDiscrepancy(transfer, discrepancy, "ADMIN", "Duyệt lại"));
        Assert.Equal("Duyệt", discrepancy.HuongXuLy);
    }

    [Fact]
    public void Resolved_pickup_loss_is_not_counted_again_at_handover()
    {
        var transfer = Transfer();
        Assert.Null(WarehouseTransferWorkflow.ConfirmCount(transfer, TransferDiscrepancyStage.Pickup, 8, "Thiếu 2"));
        Assert.Null(WarehouseTransferWorkflow.ResolveDiscrepancy(transfer, Assert.Single(transfer.SaiLechBanGiaos), "ADMIN", "Duyệt"));
        Assert.Null(WarehouseTransferWorkflow.ConfirmCount(transfer, TransferDiscrepancyStage.Handover, 8, null));
        Assert.Single(transfer.SaiLechBanGiaos);
        Assert.Equal(WarehouseTransferState.WaitingForDestinationReceipt, transfer.TrangThai);
    }

    [Fact]
    public void SqlServer_model_preserves_one_to_many_and_unique_stage_and_pending_guards()
    {
        using var context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=ModelOnly;Integrated Security=true;TrustServerCertificate=true").Options);
        var model = context.Model.FindEntityType(typeof(SaiLechBanGiao))!;
        Assert.Contains(model.GetForeignKeys(), fk => fk.PrincipalEntityType.ClrType == typeof(LenhChuyenKho) && !fk.IsUnique);
        Assert.Contains(model.GetIndexes(), i => i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(new[] { "MaLenhChuyen", "GiaiDoan" }));
        Assert.Contains(model.GetIndexes(), i => i.IsUnique && i.GetFilter() == "[TrangThai] = N'Chờ xử lý'");
        Assert.Equal(TransferDiscrepancyStage.Handover, model.FindProperty("GiaiDoan")!.GetDefaultValue());
        Assert.NotNull(context.Model.FindEntityType(typeof(LenhChuyenKho))!.FindProperty("SoKienNhapKhoThucTe"));
        Assert.Contains("GiaiDoan", context.LenhChuyenKhos.Include(l => l.SaiLechBanGiaos).ToQueryString());
    }
}
