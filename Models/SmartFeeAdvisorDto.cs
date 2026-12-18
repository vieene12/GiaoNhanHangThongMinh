// ============================================================================
// SmartFeeAdvisorDto.cs — DTO tư vấn cước phí thông minh & gợi ý tối ưu khối lượng/COD.
// ============================================================================

namespace SDMS.Models;

public sealed record SmartFeeAdviceDto(
    decimal DeclaredWeightKg,
    decimal ProvisionalFee,
    decimal EstimatedActualWeightKg,
    decimal PotentialAdjustedFee,
    decimal PotentialFeeDelta,
    decimal? NextBracketThresholdKg,
    string RiskLevel,
    bool IsNearBracketBoundary,
    bool IsWeightOutlier,
    int SampleSize,
    decimal HistoricalActualToDeclaredRatio,
    decimal HistoricalFeeIncreaseRatePercent,
    IReadOnlyList<string> Warnings,
    string Recommendation,
    string Basis);
