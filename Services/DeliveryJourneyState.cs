namespace SDMS.Services;

public static class DeliveryJourneyState
{
    public const string WaitingForPickup = "Chờ shipper lấy hàng";
    public const string LegacyWaitingForPickup = "Chờ shipper lấy";
    public const string Received = "Đã nhận hàng";
    public const string Delivering = "Đang giao";
    public const string Succeeded = OrderStateMachine.GiaoThanhCong;
    public const string Failed = OrderStateMachine.GiaoThatBai;
    public const string Withdrawn = "Đã thu hồi phân công";

    public static readonly string[] ActiveStates = { WaitingForPickup, LegacyWaitingForPickup, Received, Delivering };

    public static bool IsWaitingForPickup(string state) =>
        state == WaitingForPickup || state == LegacyWaitingForPickup;

    public static bool IsTerminal(string state) =>
        state == Succeeded || state == Failed || state == Withdrawn;
}
