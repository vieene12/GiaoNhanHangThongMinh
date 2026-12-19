// ============================================================================
// ShipperRoutePlanDto.cs — DTO cho gợi ý thứ tự giao hàng theo cụm địa lý và cảnh báo đơn khó giao (Shipper AI).
// ============================================================================

namespace SDMS.Models;

public sealed record ShipperStopAdviceDto(
    string JourneyId,
    string OrderId,
    int StopOrder,
    string ClusterKey,
    string ClusterLabel,
    int PriorityScore,
    string PriorityLabel,
    IReadOnlyList<string> PriorityReasons,
    string RiskLevel,
    int RiskScore,
    IReadOnlyList<string> RiskReasons,
    string SuggestedAction,
    bool IsReturnTask,
    decimal CodAmount,
    string TargetAddress);

public sealed record ShipperRoutePlanDto(
    int TotalActiveStops,
    int ClusterCount,
    int HighRiskCount,
    int MediumRiskCount,
    int UrgentStopCount,
    IReadOnlyList<ShipperStopAdviceDto> OrderedStops,
    IReadOnlyDictionary<string, ShipperStopAdviceDto> StopsByJourneyId,
    string SummaryNote,
    DateTime GeneratedAt);
