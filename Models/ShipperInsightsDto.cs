// ============================================================================
// ShipperInsightsDto.cs — DTO cho thống kê năng suất cá nhân của Shipper (Feature 5).
// ============================================================================

namespace SDMS.Models;

public sealed record ShipperAreaStatDto(
    string AreaName,
    int TotalJourneys,
    int DeliveredCount,
    int FailedCount,
    decimal SuccessRatePercent);

public sealed record ShipperInsightsDto(
    string ShipperId,
    string ShipperName,
    int Last7DaysTotal,
    int Last7DaysDelivered,
    int Last7DaysFailed,
    decimal Last7DaysSuccessRate,
    int Last30DaysTotal,
    int Last30DaysDelivered,
    int Last30DaysFailed,
    decimal Last30DaysSuccessRate,
    int Last30DaysRedeliveryCount,
    int Last30DaysShiftsWorked,
    decimal AvgDeliveredPerShift,
    decimal? AvgDeliveryMinutes,
    decimal CodHeldAmount,
    decimal Last30DaysCodCollected,
    int ActiveDeliveriesCount,
    int ActiveTransfersCount,
    IReadOnlyList<ShipperAreaStatDto> TopAreas,
    IReadOnlyList<string> ImprovementTips,
    DateTime GeneratedAt);
