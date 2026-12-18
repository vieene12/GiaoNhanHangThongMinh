// ============================================================================
// CustomerInsightsDto.cs — DTO thống kê cá nhân hóa cho khách hàng (đơn hàng, chi phí, tỉnh đến).
// ============================================================================

namespace SDMS.Models;

public sealed record DeliveryRiskHintDto(
    string OrderId,
    string RiskLevel,
    int RiskScore,
    decimal? ProvinceFailureRatePercent,
    IReadOnlyList<string> Reasons,
    string SuggestedAction);

public sealed record CustomerProvinceStatDto(
    string ProvinceName,
    int TotalOrders,
    int DeliveredOrders,
    int ReturnedOrders,
    decimal SuccessRate,
    decimal ReturnRate,
    decimal? AvgDeliveryHours);

public sealed record CustomerInsightsDto(
    string CustomerName,
    int TotalOrders,
    int DeliveredOrders,
    int ReturnedOrders,
    int ActiveOrders,
    int RedeliveredOrders,
    decimal SuccessRate,
    decimal ReturnRate,
    decimal? AvgDeliveryHours,
    decimal TotalShippingFees,
    int FeeIncreasedOrders,
    decimal TotalCodExpected,
    decimal TotalCodCollected,
    decimal TotalCodRemaining,
    IReadOnlyList<CustomerProvinceStatDto> TopProvinces,
    IReadOnlyList<DeliveryRiskHintDto> RiskyActiveOrders,
    IReadOnlyList<string> OptimizationTips,
    DateTime GeneratedAt);
