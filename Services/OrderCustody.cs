// ============================================================================
// OrderCustody.cs — Xác định và mô tả bên đang chịu trách nhiệm giữ hàng thực tế (Kho / Shipper / Khách).
// ============================================================================

using SDMS.Models;

namespace SDMS.Services;

public static class OrderCustody
{
    public static string Describe(DonHang order, IEnumerable<LenhChuyenKho> transfers)
    {
        if (order.TrangThaiDonHang == OrderStateMachine.MoiTao) return "Người gửi giữ hàng — chờ tiếp nhận";
        if (order.TrangThaiDonHang == OrderStateMachine.GiaoThanhCong) return "Đã bàn giao người nhận";
        if (order.TrangThaiDonHang == DeliveryTaskKind.Returned) return "Đã hoàn và bàn giao người gửi";
        if (order.TrangThaiDonHang == WarehouseRules.Returned || order.TrangThaiDonHang == WarehouseRules.Refused)
            return "Người gửi giữ hàng; kho không giữ";
        var transfer = transfers.Where(t => t.MaDonHang == order.MaDonHang && WarehouseTransferState.ActiveStates.Contains(t.TrangThai))
            .OrderByDescending(t => t.SoThuTuChang).FirstOrDefault();
        if (transfer != null)
        {
            var owner = transfer.ThoiGianNhanVanChuyen == null ? "Admin kho " + transfer.MaKhoNguon : "Shipper " + transfer.MaShipperLienKho;
            return transfer.TrangThai == WarehouseTransferState.AwaitingDiscrepancyResolution ? "Đang xử lý sự cố — " + owner
                : transfer.TrangThai == WarehouseTransferState.WaitingForDestinationReceipt ? "Chờ nhập kho đích — " + owner
                : transfer.ThoiGianNhanVanChuyen == null ? "Chờ bàn giao liên kho — " + owner : "Đang vận chuyển — " + owner;
        }
        var journey = order.HanhTrinhDonHangs.OrderByDescending(h => h.ThoiGianTiepNhan).FirstOrDefault(h =>
            DeliveryJourneyState.ActiveStates.Contains(h.TrangThai)
            || ((h.TrangThai == DeliveryJourneyState.Failed || h.TrangThai == DeliveryTaskKind.ReturnFailed)
                && h.TrangThaiXuLyThatBai != FailedDeliveryResolutionState.Returned));
        if (journey != null && (journey.TrangThai == DeliveryJourneyState.Received || journey.TrangThai == DeliveryJourneyState.Delivering
            || DeliveryTaskKind.Failed(journey)))
            return (DeliveryTaskKind.Failed(journey) ? "Đang xử lý sự cố — " : "Shipper đang giữ — ") + journey.MaNhanVien;
        var stock = order.TonKhos.FirstOrDefault(t => t.TrangThai == "Trong kho" || t.TrangThai == WarehouseRules.HoldStock);
        if (stock != null) return stock.SoLuongKienHang == 0 ? "Sự cố thiếu toàn bộ — Admin kho " + stock.MaKhoHang
            : (stock.TrangThai == WarehouseRules.HoldStock ? "Tạm giữ tại kho — Admin " : "Trong kho — Admin ") + stock.MaKhoHang;
        var export = order.XuatKhos.OrderByDescending(x => x.ThoiGianXuat).FirstOrDefault();
        if (journey != null && DeliveryJourneyState.IsWaitingForPickup(journey.TrangThai))
            return "Chờ bàn giao Shipper — Admin kho " + export?.MaKhoHang;
        return "Chưa xác định bàn giao — cần đối chiếu chứng từ";
    }
}
