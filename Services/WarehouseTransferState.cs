// ============================================================================
// WarehouseTransferState.cs — Định nghĩa các trạng thái vòng đời Lệnh chuyển kho liên kho.
// ============================================================================

namespace SDMS.Services;

public static class WarehouseTransferState
{
    public const string WaitingForSourceExport = "Chờ xác nhận xuất kho";
    public const string WaitingForCarrierPickup = "Chờ Shipper liên kho nhận";
    public const string InTransit = "Đang vận chuyển";
    public const string AwaitingDiscrepancyResolution = "Chờ xử lý sai lệch";
    public const string WaitingForDestinationReceipt = "Chờ nhập kho đích";
    public const string Completed = "Hoàn thành";
    public const string CompletedWithLoss = "Kết thúc thiếu toàn bộ";

    public static readonly string[] ActiveStates =
    {
        WaitingForSourceExport,
        WaitingForCarrierPickup,
        InTransit,
        AwaitingDiscrepancyResolution,
        WaitingForDestinationReceipt
    };
}
