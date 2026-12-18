// ============================================================================
// OperationsAnalyticsDto.cs — Các DTO phân tích hiệu suất vận hành (SLA, 63 kho, Shipper, cảnh báo).
// ============================================================================

namespace SDMS.Models;

public sealed record DeliveryOutcomeSummaryDto(
    int TotalCustomerJourneys,
    int SucceededCount,
    int FailedCount,
    int ActiveCount,
    int RedeliveryCount,
    int ReturnSucceededCount,
    int ReturnFailedCount,
    decimal SuccessRate,
    decimal FailureRate,
    decimal RedeliveryRate,
    decimal ReturnRate);

public sealed record PeriodComparisonDto(
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    DeliveryOutcomeSummaryDto PreviousSummary,
    decimal SuccessRateDelta,
    decimal FailureRateDelta,
    decimal RedeliveryRateDelta,
    decimal ReturnRateDelta,
    int CompletedJourneysDelta);

public sealed record WarehousePerformanceDto(
    string WarehouseId,
    string WarehouseName,
    string Status,
    int Capacity,
    int CurrentStockPackages,
    int HeldStockPackages,
    decimal UtilizationPercent,
    int ReceiptsCount,
    int ExportsCount,
    int CustomerJourneys,
    int SucceededJourneys,
    int FailedJourneys,
    int RedeliveryJourneys,
    int ReturnJourneys,
    decimal SuccessRate,
    decimal FailureRate,
    decimal RedeliveryRate,
    decimal ReturnRate,
    int TransfersOut,
    int TransfersIn,
    int DiscrepancyCount,
    int PendingDiscrepancyCount,
    string HealthStatus);

public sealed record ShipperProductivityDto(
    string ShipperId,
    string ShipperName,
    string WorkStatus,
    int ShiftsWorked,
    int TotalJourneys,
    int SucceededJourneys,
    int FailedJourneys,
    int RedeliveryJourneys,
    int ReturnJourneys,
    int TransfersHandled,
    decimal SuccessRate,
    decimal FailureRate,
    decimal AvgJourneysPerShift,
    string ProductivityTier);

public sealed record OperationalAnomalyDto(
    string Severity,
    string Category,
    string EntityId,
    string EntityName,
    string Title,
    string MetricEvidence,
    string Explanation);

public sealed record OperationalRecommendationDto(
    string Priority,
    string Category,
    string Target,
    string Action,
    string Reason,
    string ExpectedImpact,
    string? ActionController = null,
    string? ActionName = null);

public sealed record OperationsAnalyticsDto(
    DateOnly FromDate,
    DateOnly ToDate,
    int RangeDays,
    string? WarehouseId,
    string? CompareWarehouseId,
    IReadOnlyList<KhoHang> AllWarehouses,
    DeliveryOutcomeSummaryDto Summary,
    PeriodComparisonDto Comparison,
    IReadOnlyList<WarehousePerformanceDto> Warehouses,
    WarehousePerformanceDto? SelectedWarehouse,
    WarehousePerformanceDto? ComparedWarehouse,
    IReadOnlyList<ShipperProductivityDto> Shippers,
    IReadOnlyList<OperationalAnomalyDto> Anomalies,
    IReadOnlyList<OperationalRecommendationDto> Recommendations,
    IReadOnlyList<string> MethodologyNotes);
