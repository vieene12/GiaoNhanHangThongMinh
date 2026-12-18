// ============================================================================
// CustomerAssistantDto.cs — DTO yêu cầu/phản hồi cho Trợ lý AI Khách hàng (Customer).
// ============================================================================

namespace SDMS.Models;

public sealed record CustomerEvidenceDto(
    string Source,
    string Item,
    string Value,
    string Timestamp);

public sealed record CustomerActionLinkDto(
    string Label,
    string Controller,
    string Action);

public sealed record CustomerAssistantAnswerDto(
    string Question,
    string Intent,
    string IntentLabel,
    bool IsClarification,
    bool IsMutationRefused,
    DateTime GeneratedAt,
    string Summary,
    IReadOnlyList<string> Highlights,
    IReadOnlyList<CustomerEvidenceDto> Evidence,
    IReadOnlyList<CustomerActionLinkDto> ActionLinks,
    IReadOnlyList<string> FollowUpQuestions);

public sealed record CustomerAssistantViewModel(
    string CustomerName,
    string? Question,
    CustomerAssistantAnswerDto? Answer,
    IReadOnlyList<string> SuggestedQuestions);
