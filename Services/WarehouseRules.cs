// ============================================================================
// WarehouseRules.cs — Các quy tắc kiểm tra điều kiện xuất kho, tạm giữ và xác nhận phí.
// ============================================================================

using SDMS.Models;

namespace SDMS.Services;

public static class WarehouseRules
{
    public const string AwaitingInspection = "Chưa kiểm định";
    public const string AwaitingApproval = "Chờ xác nhận phí";
    public const string Accepted = "Đã chấp thuận";
    public const string NotRequired = "Không cần xác nhận";
    public const string Declined = "Đã từ chối phí";
    public const string Held = "Tạm giữ tại kho";
    public const string AwaitingSender = "Chờ trả người gửi tại kho";
    public const string Refused = "Từ chối tiếp nhận";
    public const string Returned = "Đã trả người gửi tại kho";
    public const string HoldStock = "Tạm giữ";
    public const string Pass = "Đạt";
    public const string Hold = "Tạm giữ";
    public const string Reject = "Từ chối";
    public const string Prohibited = "XL_CAM";
    public static readonly IReadOnlyDictionary<string, string> Classifications = new Dictionary<string, string>
    {
        ["XL_THUONG"] = "Hàng thông thường", ["XL_DEVO"] = "Hàng dễ vỡ", ["XL_LONG"] = "Hàng chất lỏng",
        ["XL_CONGKENH"] = "Hàng cồng kềnh", ["XL_GIATRI"] = "Hàng giá trị cao",
        ["XL_BAOQUAN"] = "Hàng cần điều kiện bảo quản đặc biệt", [Prohibited] = "Hàng không được phép vận chuyển"
    };
    public static string Classification(string? id) => id != null && Classifications.TryGetValue(id, out var name) ? name : "Chưa phân loại (dữ liệu cũ)";
    public static bool CanExport(DonHang order) => order.MaPhanLoaiHang != Prohibited
        && (order.TrangThaiXacNhanPhi == null || (order.PhiChinhThuc != null
            && (order.TrangThaiXacNhanPhi == Accepted || order.TrangThaiXacNhanPhi == NotRequired)));
}
