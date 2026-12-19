// ============================================================================
// ShipperShiftGuardDto.cs — DTO cho Trợ lý cảnh báo ca làm việc, tiến độ giao & tiền COD đang giữ (Feature 3).
// ============================================================================

namespace SDMS.Models;

public sealed record ShipperShiftGuardDto(
    string RiskLevel,
    string? ActiveShiftId,
    string? ActiveShiftName,
    DateTime? ShiftEndAt,
    int? MinutesRemaining,
    bool HasCheckedIn,
    int ActiveDeliveriesCount,
    int UnreturnedFailedCount,
    decimal AvgMinutesPerDelivery,
    string PaceBasis,
    int EstimatedMinutesNeeded,
    bool IsLikelyToOverrunShift,
    decimal CodHeldAmount,
    decimal CurrentBatchWeightKg,
    decimal? ShiftWeightLimitKg,
    decimal? WeightUtilizationPercent,
    bool CanCleanlyCloseShift,
    IReadOnlyList<string> Alerts,
    IReadOnlyList<string> Checklist,
    DateTime GeneratedAt);
