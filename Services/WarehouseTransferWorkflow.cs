// ============================================================================
// WarehouseTransferWorkflow.cs — Máy trạng thái xử lý xuất kho nguồn, nhận kho đích và biên bản sai lệch liên kho.
// ============================================================================

using SDMS.Models;

namespace SDMS.Services;

public static class TransferDiscrepancyStage
{
    public const string Pickup = "Nhận vận chuyển";
    public const string Handover = "Bàn giao";
    public const string DestinationReceipt = "Nhập kho đích";
}

public static class WarehouseTransferWorkflow
{
    public const string Pending = "Chờ xử lý";
    public const string Resolved = "Đã xử lý";

    private static (string RequiredState, string NextState, int? Expected, int? Actual) GetStep(LenhChuyenKho transfer, string stage) => stage switch
    {
        TransferDiscrepancyStage.Pickup => (WarehouseTransferState.WaitingForCarrierPickup,
            WarehouseTransferState.InTransit, transfer.SoKienXuat, transfer.SoKienShipperNhan),
        TransferDiscrepancyStage.Handover => (WarehouseTransferState.InTransit,
            WarehouseTransferState.WaitingForDestinationReceipt, transfer.SoKienShipperNhan, transfer.SoKienBanGiaoThucTe),
        TransferDiscrepancyStage.DestinationReceipt => (WarehouseTransferState.WaitingForDestinationReceipt,
            WarehouseTransferState.WaitingForDestinationReceipt, transfer.SoKienBanGiaoThucTe, transfer.SoKienNhapKhoThucTe),
        _ => throw new ArgumentOutOfRangeException(nameof(stage))
    };

    public static string? ConfirmCount(LenhChuyenKho transfer, string stage, int actual, string? description)
    {
        var step = GetStep(transfer, stage);
        if (actual < 0 || description?.Length > 255 || step.Expected is null or <= 0
            || transfer.DonHang?.TrangThaiDonHang != OrderStateMachine.DangChuyenKho
            || transfer.TrangThai != step.RequiredState
            || transfer.SaiLechBanGiaos.Any(s => s.TrangThai == Pending))
            return "Số kiện hoặc trạng thái lệnh không hợp lệ; không thể bỏ qua bước hoặc sai lệch đang chờ xử lý.";

        var existing = transfer.SaiLechBanGiaos.SingleOrDefault(s => s.GiaiDoan == stage);
        if (existing != null)
        {
            // Destination stock is entered only after Admin approves this recorded count.
            return stage == TransferDiscrepancyStage.DestinationReceipt && existing.TrangThai == Resolved
                && existing.SoKienThucNhan == actual && step.Actual == actual && existing.SoKienDuKien == step.Expected
                ? null : "Số kiện khác biên bản đã xử lý. Không được ghi đè lịch sử kiểm đếm.";
        }

        var difference = actual - step.Expected.Value;
        if (difference != 0 && string.IsNullOrWhiteSpace(description))
            return "Phải ghi rõ mô tả khi kiểm đếm thiếu hoặc thừa kiện.";

        var now = DateTime.Now;
        switch (stage)
        {
            case TransferDiscrepancyStage.Pickup:
                transfer.SoKienShipperNhan = actual;
                transfer.ThoiGianNhanVanChuyen = now;
                break;
            case TransferDiscrepancyStage.Handover:
                transfer.SoKienBanGiaoThucTe = actual;
                transfer.ThoiGianBanGiao = now;
                break;
            case TransferDiscrepancyStage.DestinationReceipt:
                transfer.SoKienNhapKhoThucTe = actual;
                break;
        }
        transfer.TrangThai = difference == 0 ? step.NextState : WarehouseTransferState.AwaitingDiscrepancyResolution;
        if (difference != 0)
        {
            transfer.SaiLechBanGiaos.Add(new SaiLechBanGiao
            {
                MaSaiLech = "SL" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant(),
                MaLenhChuyen = transfer.MaLenhChuyen, GiaiDoan = stage,
                SoKienDuKien = step.Expected.Value, SoKienThucNhan = actual, ChenhLech = difference,
                LoaiSaiLech = difference < 0 ? "Thiếu" : "Thừa", MoTa = description!.Trim(),
                TrangThai = Pending, ThoiGianGhiNhan = now
            });
        }
        return null;
    }

    public static string? ResolveDiscrepancy(LenhChuyenKho transfer, SaiLechBanGiao discrepancy, string adminId, string resolution)
    {
        var step = GetStep(transfer, discrepancy.GiaiDoan);
        if (string.IsNullOrWhiteSpace(adminId) || string.IsNullOrWhiteSpace(resolution) || resolution.Trim().Length > 255
            || transfer.TrangThai != WarehouseTransferState.AwaitingDiscrepancyResolution
            || transfer.DonHang?.TrangThaiDonHang != OrderStateMachine.DangChuyenKho
            || !transfer.SaiLechBanGiaos.Contains(discrepancy) || discrepancy.MaLenhChuyen != transfer.MaLenhChuyen
            || discrepancy.TrangThai != Pending || transfer.SaiLechBanGiaos.Count(s => s.TrangThai == Pending) != 1
            || step.Expected != discrepancy.SoKienDuKien || step.Actual != discrepancy.SoKienThucNhan
            || discrepancy.SoKienDuKien <= 0 || discrepancy.SoKienThucNhan < 0
            || discrepancy.ChenhLech == 0 || discrepancy.ChenhLech != discrepancy.SoKienThucNhan - discrepancy.SoKienDuKien)
            return "Biên bản hoặc trạng thái lệnh không đồng bộ; chưa thể xử lý sai lệch.";

        if (discrepancy.SoKienThucNhan == 0)
        {
            if (!OrderStateMachine.CanTransition(transfer.DonHang!.TrangThaiDonHang, OrderStateMachine.SuCoChuyenKho))
                return "Trạng thái đơn không cho phép kết thúc sự cố chuyển kho.";
            transfer.DonHang.TrangThaiDonHang = OrderStateMachine.SuCoChuyenKho;
            transfer.TrangThai = WarehouseTransferState.CompletedWithLoss;
        }
        else
        {
            transfer.TrangThai = step.NextState;
        }
        discrepancy.HuongXuLy = resolution.Trim();
        discrepancy.TrangThai = Resolved;
        discrepancy.MaNguoiXuLy = adminId;
        discrepancy.ThoiGianXuLy = DateTime.Now;
        return null;
    }
}
