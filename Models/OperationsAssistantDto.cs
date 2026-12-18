// ============================================================================
// OperationsAssistantDto.cs — DTO yêu cầu/phản hồi cho Trợ lý AI Vận hành (Admin).
// ============================================================================

namespace SDMS.Models;

public sealed record AssistantEvidenceDto(
    string Source,
    string Metric,
    string Value,
    string TimeWindow);

public sealed record AssistantActionLinkDto(
    string Label,
    string Controller,
    string Action,
    string? WarehouseId = null);

public sealed record AssistantAnswerDto(
    string Question,
    string Intent,
    string IntentLabel,
    bool IsClarification,
    bool IsMutationRefused,
    DateTime GeneratedAt,
    DateOnly FromDate,
    DateOnly ToDate,
    int RangeDays,
    string Summary,
    IReadOnlyList<string> Highlights,
    IReadOnlyList<AssistantEvidenceDto> Evidence,
    IReadOnlyList<AssistantActionLinkDto> ActionLinks,
    IReadOnlyList<string> FollowUpQuestions);

public sealed record OperationsAssistantViewModel(
    string? Question,
    int RangeDays,
    AssistantAnswerDto? Answer,
    IReadOnlyList<string> SuggestedQuestions);
