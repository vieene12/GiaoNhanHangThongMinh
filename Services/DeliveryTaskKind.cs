// ============================================================================
// DeliveryTaskKind.cs — Phân loại loại nhiệm vụ giao hàng (Giao khách / Hoàn người gửi).
// ============================================================================

using SDMS.Models;

namespace SDMS.Services;

public static class DeliveryTaskKind
{
    public const string Customer = "GiaoKhach";
    public const string SenderReturn = "HoanNguoiGui";
    public const string AwaitingSenderReturn = "Chờ hoàn người gửi";
    public const string AssignedReturn = "Đã phân công hoàn người gửi";
    public const string WaitingReturnReceipt = "Chờ Shipper nhận hàng hoàn";
    public const string ReadyReturn = "Chờ xuất phát hoàn người gửi";
    public const string Returning = "Đang hoàn người gửi";
    public const string Returned = "Đã hoàn người gửi";
    public const string ReturnFailed = "Hoàn người gửi thất bại";
    public static bool IsReturn(HanhTrinhDonHang h) => h.LoaiNhiemVu == SenderReturn;
    public static string Assigned(HanhTrinhDonHang h) => IsReturn(h) ? AssignedReturn : OrderStateMachine.DaPhanCong;
    public static string WaitingReceipt(HanhTrinhDonHang h) => IsReturn(h) ? WaitingReturnReceipt : OrderStateMachine.ChoShipperNhan;
    public static string Ready(HanhTrinhDonHang h) => IsReturn(h) ? ReadyReturn : OrderStateMachine.ChoXuatPhat;
    public static string Transit(HanhTrinhDonHang h) => IsReturn(h) ? Returning : OrderStateMachine.DangGiaoHang;
    public static bool Failed(HanhTrinhDonHang h) => h.TrangThai == DeliveryJourneyState.Failed || h.TrangThai == ReturnFailed;
    public static string Label(HanhTrinhDonHang h) => IsReturn(h) ? "Hoàn người gửi" : "Giao khách";
}

public static class TaskHandoverState
{
    public const string Warehouse = "HoanKho";
    public const string Field = "GiuaShipper";
    public const string Requested = "Chờ bàn giao kho";
    public const string Approved = "Đã duyệt";
    public const string Sent = "Chờ nhận";
    public const string Completed = "Đã nhận đủ";
    public const string ExceptionAccepted = "Nhận theo biên bản";
    public const string Cancelled = "Đã hủy";
    public static readonly string[] Active = { Requested, Approved, Sent };
}
