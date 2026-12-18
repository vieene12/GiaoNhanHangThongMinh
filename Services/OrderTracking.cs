// ============================================================================
// OrderTracking.cs — Xây dựng dòng thời gian hành trình đơn hàng để hiển thị cho Khách hàng và tra cứu công khai.
// ============================================================================

using SDMS.Models;

namespace SDMS.Services;

public static class OrderTracking
{
    public static object[] CreateSteps(DonHang order)
    {
        var receivedAt = order.NhapKhos.OrderBy(n => n.ThoiGianNhap)
            .Select(n => (DateTime?)n.ThoiGianNhap).FirstOrDefault();
        var journey = order.HanhTrinhDonHangs
            .Where(h => h.TrangThai != DeliveryJourneyState.Withdrawn)
            .OrderByDescending(h => h.ThoiGianTiepNhan)
            .ThenByDescending(h => h.ThoiGianHoanThanh).FirstOrDefault();
        var pickedUp = journey != null && (journey.TrangThai == DeliveryJourneyState.Received
            || journey.TrangThai == DeliveryJourneyState.Delivering
            || journey.TrangThai == DeliveryJourneyState.Succeeded
            || journey.TrangThai == DeliveryJourneyState.Failed
            || journey.TrangThai == DeliveryTaskKind.Returned || journey.TrangThai == DeliveryTaskKind.ReturnFailed);
        var isAtWarehouse = receivedAt.HasValue || (order.TrangThaiDonHang != OrderStateMachine.MoiTao && order.TrangThaiDonHang != WarehouseRules.Refused);
        var closedAtWarehouse = order.TrangThaiDonHang == WarehouseRules.Refused || order.TrangThaiDonHang == WarehouseRules.Returned;
        var isCompleted = order.TrangThaiDonHang == OrderStateMachine.GiaoThanhCong
            || order.TrangThaiDonHang == OrderStateMachine.GiaoThatBai || closedAtWarehouse
            || order.TrangThaiDonHang == DeliveryTaskKind.Returned || order.TrangThaiDonHang == DeliveryTaskKind.ReturnFailed;
        var isShipping = pickedUp || (isCompleted && !closedAtWarehouse) || order.TrangThaiDonHang == OrderStateMachine.DangGiaoHang;
        var completedJourney = order.HanhTrinhDonHangs
            .Where(h => h.TrangThai == order.TrangThaiDonHang)
            .OrderByDescending(h => h.ThoiGianHoanThanh).FirstOrDefault();
        var completedAt = order.NgayHoanThanh ?? completedJourney?.ThoiGianHoanThanh;

        return [
            new {
                title = "Đã tiếp nhận yêu cầu", desc = "Hệ thống ghi nhận bưu gửi mới thành công.",
                time = order.ThoiGianTao.ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture), completed = true
            },
            new {
                title = "Đang xử lý tại kho bãi",
                desc = isAtWarehouse ? "Bưu gửi đã được tiếp nhận tại kho." : "Đang chờ nhập kho bãi.",
                time = receivedAt?.ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture) ?? (isAtWarehouse ? "Chưa xác định" : "Đang chờ..."),
                completed = isAtWarehouse
            },
            new {
                title = "Nhận hàng để vận chuyển",
                desc = isShipping ? "Bưu gửi đã được shipper tiếp nhận để vận chuyển." : "Chờ điều phối vận chuyển.",
                time = pickedUp ? (journey!.ThoiGianNhanHang ?? journey.ThoiGianTiepNhan).ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture)
                    : isShipping ? "Chưa xác định" : "Đang chờ...",
                completed = isShipping
            },
            new {
                title = order.TrangThaiDonHang == DeliveryTaskKind.Returned || order.TrangThaiDonHang == DeliveryTaskKind.ReturnFailed ? order.TrangThaiDonHang : closedAtWarehouse ? order.TrangThaiDonHang : !isCompleted ? "Chờ kết quả giao hàng"
                    : order.TrangThaiDonHang == OrderStateMachine.GiaoThatBai ? "Giao hàng thất bại" : "Giao hàng thành công",
                desc = order.TrangThaiDonHang == DeliveryTaskKind.Returned ? "Đã bàn giao lại người gửi; không phải giao khách thành công."
                    : order.TrangThaiDonHang == DeliveryTaskKind.ReturnFailed ? $"Chưa hoàn được người gửi. Lý do: {completedJourney?.LyDoThatBai ?? "Chưa xác định"}"
                    : closedAtWarehouse ? "Đơn kết thúc tại kho; chưa bàn giao người nhận." : !isCompleted ? "Chưa có kết quả giao hàng."
                    : order.TrangThaiDonHang == OrderStateMachine.GiaoThatBai
                        ? $"Giao hàng thất bại. Lý do: {completedJourney?.LyDoThatBai ?? "Không rõ"}"
                        : "Đã xác nhận giao hàng thành công.",
                time = isCompleted ? completedAt?.ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture) ?? "Chưa xác định" : "Đang đợi...",
                completed = isCompleted
            }
        ];
    }
}
