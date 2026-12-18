// ============================================================================
// DemandForecastDto.cs — Các DTO kết quả dự báo nhu cầu đơn hàng theo thời gian (ML.NET SSA).
// ============================================================================

namespace SDMS.Models;

public sealed record DemandPoint(DateOnly Date, int Count);
public sealed record DemandForecastPoint(DateOnly Date, int Count);

public sealed record ForecastAssumptionsDto(
    decimal SystemAveragePackagesPerOrder,
    string ConversionDescription,
    string InboundDescription,
    string OutboundDescription,
    string OverloadThresholdDescription);

public sealed record WarehouseOverloadDto(
    string WarehouseId,
    string WarehouseName,
    int Capacity,
    int CurrentPackages,
    decimal PackagesPerOrder,
    int InboundOrders7,
    int InboundPackages7,
    int OutboundPackages7,
    int ProjectedPackages7,
    int InboundOrders30,
    int InboundPackages30,
    int OutboundPackages30,
    int ProjectedPackages30,
    string InboundMethod,
    int IncomingTransferPackages = 0)
{
    public bool IsOverloaded7 => Capacity > 0 ? ProjectedPackages7 > Capacity : ProjectedPackages7 > 0;
    public bool IsOverloaded30 => Capacity > 0 ? ProjectedPackages30 > Capacity : ProjectedPackages30 > 0;
    public decimal Utilization7Percent => Capacity > 0 ? Math.Round(ProjectedPackages7 * 100m / Capacity, 1) : (ProjectedPackages7 > 0 ? 100m : 0m);
    public decimal Utilization30Percent => Capacity > 0 ? Math.Round(ProjectedPackages30 * 100m / Capacity, 1) : (ProjectedPackages30 > 0 ? 100m : 0m);
    public string StatusLabel => IsOverloaded7 ? "Quá tải 7 ngày" : IsOverloaded30 ? "Quá tải 30 ngày" : (Utilization7Percent >= 85m || Utilization30Percent >= 85m) ? "Cảnh báo cao" : "An toàn";
}

public sealed record EligibleTransferOrderDto(string OrderId, int Packages, string? ReceiverAddress);

public sealed record TransferShipperOptionDto(string ShipperId, string ShipperName, string ShiftName, DateTime ShiftEnd);

public sealed record TransferRejectionLogDto(string LogId, string AdminId, string Details, DateTime Timestamp);

public sealed record TransferRecommendationDto(
    string SourceWarehouseId,
    string SourceWarehouseName,
    int SourceCapacity,
    int SourceCurrentPackages,
    int SourceProjectedPackages7,
    int SourceProjectedPackages30,
    int ExcessPackages,
    string? RecommendedDestinationId,
    string? RecommendedDestinationName,
    int DestinationSparePackages30,
    IReadOnlyList<EligibleTransferOrderDto> EligibleOrders);

public sealed record WarehouseOverloadOverview(
    ForecastAssumptionsDto Assumptions,
    IReadOnlyList<WarehouseOverloadDto> Warehouses,
    IReadOnlyList<TransferRecommendationDto> Recommendations,
    IReadOnlyList<KhoHang> DestinationWarehouses,
    IReadOnlyList<TransferShipperOptionDto> ActiveShiftShippers,
    IReadOnlyList<TransferRejectionLogDto>? RecentRejections = null);

public sealed record DemandForecastDto(
    string? WarehouseId,
    IReadOnlyList<KhoHang> Warehouses,
    IReadOnlyList<DemandPoint> History,
    IReadOnlyList<DemandForecastPoint> Forecast,
    string Method,
    string? Trend7,
    string? Trend30,
    int Total7,
    int Total30,
    WarehouseOverloadOverview? Overload = null);
