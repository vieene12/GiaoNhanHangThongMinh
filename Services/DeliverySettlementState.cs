// ============================================================================
// DeliverySettlementState.cs — Định nghĩa các trạng thái quyết toán/đối soát COD của đơn hàng.
// ============================================================================

namespace SDMS.Services;

public static class FailedDeliveryResolutionState
{
    public const string PendingReturn = "Chờ hoàn kho";
    public const string Returned = "Đã hoàn kho";
}

public static class CodPaymentState
{
    public const string Collected = "Đã thu hộ";
    public const string Submitted = "Đã nộp";
    public const string Reconciled = "Đã đối soát";

    public static bool HasConfirmedCollection(string? state) =>
        state is Collected or Submitted or Reconciled;

    public static bool CanTransition(string? currentState, string nextState) =>
        (currentState == Collected && nextState == Submitted)
        || (currentState == Submitted && nextState == Reconciled);
}
