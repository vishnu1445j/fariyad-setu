using System.ComponentModel.DataAnnotations;

namespace FariyadSetu.Api.Dtos;

// The citizen app (CLAUDE.md section 7). A citizen only ever sees their own complaints, their
// own number masked, and nothing about any officer beyond the branch handling the work.

public record OtpRequestDto([Required] string Mobile);

public record OtpRequestResultDto(
    bool Sent,
    int RetryAfterSeconds,
    // DEMO_MODE only: the fixed code, so the demo screen can show it. Null otherwise.
    string? DemoOtp,
    string? Error);

public record OtpVerifyDto([Required] string Mobile, [Required] string Otp);

public record CitizenSessionDto(string Token, DateTimeOffset ExpiresAt, CitizenMeDto Citizen);

public record CitizenMeDto(string MobileMasked, string PreferredLanguage)
{
    /// <summary>Null until the citizen fills in the sign-up details (name, village, language).</summary>
    public string? NameGu { get; init; }
    public CitizenVillageDto? HomeVillage { get; init; }
}

public record CitizenVillageDto(string Code, string NameGu, string NameEn, string? TalukaNameGu, string? TalukaNameEn);

/// <summary>The sign-up details (team build spec section 5): full name, village, preferred language. No ID numbers.</summary>
public record CitizenProfileDto(string NameGu, string? VillageCode, string? PreferredLanguage);

public record AnalyzePreviewDto([Required] string Text, string? VillageCode);

/// <summary>What the bot shows before filing: "પાણી → સપ્લાય નથી, P1" with ✅ / ✏️.</summary>
public record AnalyzePreviewResultDto(
    string? CategoryCode,
    string? CategoryNameGu,
    string? CategoryNameEn,
    string? SubCategoryCode,
    string? SubCategoryNameGu,
    string? SubCategoryNameEn,
    string? Priority,
    double Confidence,
    // True when the AI is sure enough to route without a person checking (>= 0.75).
    bool AutoRoute,
    string Engine,
    // A safety rule made this P1 (fallen wire, contaminated water, ...).
    string? SafetyOverrideCode,
    string? VillageCode);

public record CitizenMessageDto(
    Guid Id,
    string Direction,
    string Kind,
    string? BodyGu,
    string? BodyEn,
    Guid? AttachmentId,
    string? TemplateKey,
    DateTimeOffset CreatedAt);

public record CitizenTicketDto(
    string TicketNo,
    string Status,
    string StatusGu,
    string? CategoryCode,
    string? CategoryNameGu,
    string? CategoryNameEn,
    string? SubCategoryNameGu,
    string? SubCategoryNameEn,
    string Priority,
    string? VillageNameGu,
    string? VillageNameEn,
    string? BranchNameGu,
    DateTimeOffset CreatedAt,
    DateTimeOffset? DueAt,
    string DueState,
    string? DuplicateOfTicketNo,
    // Resolved or closed, no feedback yet, inside the 7-day window: show 👍 / 👎.
    bool CanGiveFeedback,
    bool? Satisfied,
    // Waiting for the citizen: the officer asked a question.
    bool AwaitingReply,
    DateTimeOffset LastActivityAt);

public record CitizenTicketDetailDto(
    CitizenTicketDto Ticket,
    IReadOnlyList<PublicTimelineEntryDto> Timeline,
    IReadOnlyList<CitizenMessageDto> Messages,
    IReadOnlyList<AttachmentDto> Attachments);

public record CitizenFileResultDto(
    CitizenTicketDto Ticket,
    IReadOnlyList<CitizenMessageDto> Messages,
    // True when this was a resend from the offline queue and the complaint already existed.
    bool AlreadyFiled);

public record CitizenReplyDto([Required] string Text);

public record CitizenFeedbackDto(bool IsSatisfied, string? Comment);

// ---------------------------------------------------------------- Web Push (Step 8)

/// <summary>Null PublicKey: push is not configured (no VAPID keys) - the app then does not ask.</summary>
public record PushKeyDto(string? PublicKey);

public record PushKeysDto([Required] string P256dh, [Required] string Auth);

/// <summary>Exactly what the browser's PushSubscription.toJSON() gives, plus the app language.</summary>
public record PushSubscribeDto([Required] string Endpoint, [Required] PushKeysDto Keys, string? Lang);

public record PushUnsubscribeDto([Required] string Endpoint);
