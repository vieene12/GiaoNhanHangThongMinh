// ============================================================================
// ShipperAssistantDto.cs — DTO cho Trợ lý AI hỏi đáp nhanh dành cho Shipper (Feature 4, chỉ đọc).
// ============================================================================

namespace SDMS.Models;

public enum ShipperAssistantIntent
{
    ActiveDeliveries,
    RoutePriority,
    CodHeld,
    ShiftSchedule,
    InterWarehouseTransfers,
    PersonalPerformance,
    OrderLookup,
    MutationRefused,
    Unknown
}

public sealed record ShipperEvidenceItem(
    string Source,
    string Item,
    string Value,
    string Timestamp);

public sealed record ShipperActionLink(
    string Label,
    string Controller,
    string Action);

public sealed record ShipperAssistantAnswerDto(
    ShipperAssistantIntent Intent,
    string IntentLabel,
    string Summary,
    IReadOnlyList<string> Highlights,
    IReadOnlyList<ShipperEvidenceItem> Evidence,
    IReadOnlyList<ShipperActionLink> ActionLinks,
    IReadOnlyList<string> FollowUpQuestions,
    DateTime GeneratedAt,
    bool IsClarification = false,
    bool IsMutationRefused = false);

public sealed record ShipperAssistantViewModel(
    string ShipperName,
    string? Question,
    ShipperAssistantAnswerDto? Answer,
    IReadOnlyList<string> SuggestedQuestions);
