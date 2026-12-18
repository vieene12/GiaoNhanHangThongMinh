// ============================================================================
// OrderStateMachine.cs — Máy trạng thái hợp lệ cho vòng đời Đơn hàng (chống chuyển trạng thái sai quy trình).
// ============================================================================

namespace SDMS.Services;

public static class OrderStateMachine
{
    public const string MoiTao = "Mới tạo";
    public const string DaNhapKho = "Đã nhập kho";
    public const string ChoChuyenKho = "Chờ chuyển kho";
    public const string DangChuyenKho = "Đang chuyển kho";
    public const string SuCoChuyenKho = "Sự cố chuyển kho";
    public const string DaPhanCong = "Đã phân công";
    public const string ChoShipperNhan = "Chờ Shipper nhận hàng";
    public const string ChoXuatPhat = "Chờ xuất phát giao khách";
    public const string DangGiaoHang = "Đang giao hàng";
    public const string GiaoThanhCong = "Giao hàng thành công";
    public const string GiaoThatBai = "Giao hàng thất bại";

    private static readonly IReadOnlyDictionary<string, HashSet<string>> AllowedTransitions =
        new Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
        {
            [MoiTao] = new(StringComparer.Ordinal) { DaNhapKho, WarehouseRules.Held, WarehouseRules.Refused, WarehouseRules.AwaitingSender },
            [DaNhapKho] = new(StringComparer.Ordinal) { DaPhanCong, ChoChuyenKho, WarehouseRules.Held, WarehouseRules.AwaitingSender },
            [ChoChuyenKho] = new(StringComparer.Ordinal) { DangChuyenKho },
            [DangChuyenKho] = new(StringComparer.Ordinal) { DaNhapKho, SuCoChuyenKho },
            [DaPhanCong] = new(StringComparer.Ordinal) { ChoShipperNhan, DaNhapKho },
            [ChoShipperNhan] = new(StringComparer.Ordinal) { ChoXuatPhat, DaNhapKho, WarehouseRules.Held },
            [ChoXuatPhat] = new(StringComparer.Ordinal) { DangGiaoHang, DaNhapKho, WarehouseRules.Held },
            [DangGiaoHang] = new(StringComparer.Ordinal) { GiaoThanhCong, GiaoThatBai, DaNhapKho, WarehouseRules.Held },
            [GiaoThatBai] = new(StringComparer.Ordinal) { DaNhapKho },
            [WarehouseRules.Held] = new(StringComparer.Ordinal) { DaNhapKho, WarehouseRules.AwaitingSender, WarehouseRules.Returned },
            [WarehouseRules.AwaitingSender] = new(StringComparer.Ordinal) { WarehouseRules.Returned },
            [DeliveryTaskKind.AwaitingSenderReturn] = new(StringComparer.Ordinal) { DeliveryTaskKind.AssignedReturn },
            [DeliveryTaskKind.AssignedReturn] = new(StringComparer.Ordinal) { DeliveryTaskKind.WaitingReturnReceipt, DeliveryTaskKind.AwaitingSenderReturn },
            [DeliveryTaskKind.WaitingReturnReceipt] = new(StringComparer.Ordinal) { DeliveryTaskKind.ReadyReturn, DeliveryTaskKind.AwaitingSenderReturn, WarehouseRules.Held },
            [DeliveryTaskKind.ReadyReturn] = new(StringComparer.Ordinal) { DeliveryTaskKind.Returning, DeliveryTaskKind.AwaitingSenderReturn, WarehouseRules.Held },
            [DeliveryTaskKind.Returning] = new(StringComparer.Ordinal) { DeliveryTaskKind.Returned, DeliveryTaskKind.ReturnFailed, DeliveryTaskKind.AwaitingSenderReturn, WarehouseRules.Held },
            [DeliveryTaskKind.ReturnFailed] = new(StringComparer.Ordinal) { DeliveryTaskKind.AwaitingSenderReturn, WarehouseRules.Held }
        };

    public static bool CanTransition(string currentState, string nextState) =>
        AllowedTransitions.TryGetValue(currentState, out var allowed) && allowed.Contains(nextState);

    public static void EnsureTransition(string currentState, string nextState)
    {
        if (!CanTransition(currentState, nextState))
        {
            throw new InvalidOperationException(
                $"Không được chuyển trạng thái đơn hàng từ '{currentState}' sang '{nextState}'.");
        }
    }
}
