using System.ComponentModel.DataAnnotations;
using FariyadSetu.Api.Domain;

namespace FariyadSetu.Api.Dtos;

// ---------------------------------------------------------------- auth

public record LoginRequest(string Username, string Password);

/// <summary>The choices on the DDO's create-officer form: roles, the areas each can hold, and branches.</summary>
public record OfficerFormOptionsDto(
    IReadOnlyList<OfficerRoleOptionDto> Roles,
    IReadOnlyList<JurisdictionOptionDto> Jurisdictions,
    IReadOnlyList<BranchOptionDto> Branches);

public record OfficerRoleOptionDto(string Code, string NameGu, string NameEn, IReadOnlyList<string> Levels, bool NeedsBranch);
public record JurisdictionOptionDto(string Code, string Level, string NameGu, string NameEn, string? ParentCode, bool IsSample);
public record BranchOptionDto(string Code, string NameGu, string NameEn, IReadOnlyList<string> Levels);

/// <summary>One row of /admin/officers. The mobile is masked like everywhere else.</summary>
public record OfficerAdminRowDto(
    Guid Id, string Code, string NameGu, string NameEn, string Role,
    string JurisdictionCode, string JurisdictionNameGu, string JurisdictionLevel,
    string? BranchCode, string? BranchNameGu, string? Email, string MobileMasked,
    bool IsActive, bool IsSample, bool MustChangePassword, DateTimeOffset? LockedUntil);

/// <summary>Shown once to the DDO, who passes it to the officer; it must be changed at first sign-in.</summary>
public record OfficerCreatedDto(OfficerAdminRowDto Officer, string TemporaryPassword);
public record TemporaryPasswordDto(string TemporaryPassword);
public record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public record LoginResponse(
    string Token,
    DateTimeOffset ExpiresAt,
    OfficerDto Officer);

public record OfficerDto(
    Guid Id,
    string Code,
    string NameGu,
    string NameEn,
    string Role,
    string? DesignationGu,
    string? BranchCode,
    string? BranchNameGu,
    string JurisdictionCode,
    string JurisdictionNameGu,
    string JurisdictionLevel,
    // Always masked - the real number never leaves the API.
    string MobileMasked)
{
    /// <summary>True while the officer holds a temporary password: the web app sends them to /change-password.</summary>
    public bool MustChangePassword { get; init; }
}

// ---------------------------------------------------------------- tickets

public class CreateTicketDto
{
    /// <summary>What the citizen actually said or wrote, in Gujarati.</summary>
    [Required, MinLength(5), MaxLength(5000)]
    public string Text { get; set; } = "";

    /// <summary>10-digit Indian mobile. Stored encrypted; echoed back masked.</summary>
    [Required]
    public string Mobile { get; set; } = "";

    [MaxLength(200)]
    public string? CitizenNameGu { get; set; }

    /// <summary>Village code from data/masters/jurisdictions.csv, e.g. GP-BOT-01-V1.</summary>
    public string? VillageCode { get; set; }

    public Guid? VillageId { get; set; }

    /// <summary>
    /// Sub-category code. Until the AI service lands in Step 4 this is how a ticket gets
    /// classified; leave it out and the ticket goes to the triage queue instead.
    /// </summary>
    public string? SubCategoryCode { get; set; }

    public TicketChannel Channel { get; set; } = TicketChannel.Operator;

    public string? SwagatRef { get; set; }
}

public record TicketActionDto(
    [Required] string Action,
    string? Note,
    string? BranchCode,
    string? Question,
    string? Remark);

public record FeedbackDto(bool IsSatisfied, int? Rating, string? Comment);

public record TriageDecisionDto(
    [Required] Guid TicketId,
    [Required] string SubCategoryCode);

/// <summary>One row in the officer queue.</summary>
public record TicketListItemDto(
    Guid Id,
    string TicketNo,
    string Status,
    string Priority,
    string? CategoryNameGu,
    string? SubCategoryNameGu,
    string? VillageNameGu,
    string? BranchNameGu,
    DateTimeOffset CreatedAt,
    DateTimeOffset? DueAt,
    // green / amber / red, from the share of the SLA already used.
    string DueState,
    int EscalationLevel,
    bool IsDuplicate,
    string CitizenMobileMasked,
    // None, Reminder50, Warning80, BreachedL1 or BreachedL2 - the rungs of the ladder already fired.
    string SlaStage,
    // 0 at the start of the SLA, 100 at the deadline, more once overdue. Frozen while paused.
    int PercentUsed)
{
    /// <summary>English names and the category code, for the English toggle and the category icon.</summary>
    public LabelsDto Labels { get; init; } = LabelsDto.Empty;

    /// <summary>Filled only by the triage queue: what the analyser would have chosen.</summary>
    public IReadOnlyList<SuggestionDto>? Suggestions { get; init; }

    /// <summary>The citizen said the AI's subject was wrong and asked for a person to decide.</summary>
    public bool CitizenAskedReview { get; init; }
}

/// <summary>The English side of every Gujarati name on a ticket, plus the category code.</summary>
public record LabelsDto(
    string? CategoryCode, string? CategoryNameEn, string? SubCategoryNameEn,
    string? VillageNameEn, string? BranchNameEn, string? AssignedOfficerNameEn)
{
    public static readonly LabelsDto Empty = new(null, null, null, null, null, null);
}

public record TicketEventDto(
    string Type,
    string? FromStatus,
    string? ToStatus,
    string ActorKind,
    string? ActorNameGu,
    string? Note,
    DateTimeOffset CreatedAt);

public record TicketDetailDto(
    Guid Id,
    string TicketNo,
    string Status,
    string Priority,
    string Channel,
    string TextOriginal,
    string? SummaryGu,
    string? SummaryEn,
    string? CategoryNameGu,
    string? SubCategoryCode,
    string? SubCategoryNameGu,
    string? VillageNameGu,
    string? VillageCode,
    string? BranchNameGu,
    string? AssignedOfficerNameGu,
    string? RoutingLevel,
    int? SlaDays,
    DateTimeOffset CreatedAt,
    DateTimeOffset? DueAt,
    string DueState,
    int EscalationLevel,
    int ReopenCount,
    int RerouteCount,
    string? DuplicateOfTicketNo,
    string? ResolutionRemark,
    string CitizenMobileMasked,
    string SlaStage,
    int PercentUsed,
    DateTimeOffset? SlaStartedAt,
    // Set while the clock is stopped waiting for the citizen.
    DateTimeOffset? PausedAt,
    // When the escalation job will next look at this ticket; null if nothing is pending.
    DateTimeOffset? NextCheckAt,
    AiPredictionDto? AiPrediction,
    IReadOnlyList<TicketEventDto> Timeline,
    IReadOnlyList<string> AllowedNextStatuses)
{
    /// <summary>Voice note, scans, photos, proof of work - fetch each from /api/attachments/{id}.</summary>
    public IReadOnlyList<AttachmentDto> Attachments { get; init; } = Array.Empty<AttachmentDto>();

    public LabelsDto Labels { get; init; } = LabelsDto.Empty;

    /// <summary>Where the citizen's phone was when they filed, if they chose to share it (Step 7).</summary>
    public GeoPointDto? Location { get; init; }
}

public record GeoPointDto(double Lat, double Lng, double? AccuracyM);

public record AttachmentDto(Guid Id, string Kind, string FileName, string ContentType, long SizeBytes, DateTimeOffset CreatedAt);

/// <summary>What the web app needs to know before anyone signs in.</summary>
public record AppConfigDto(bool DemoMode, string Version);

public record AiPredictionDto(
    string Engine,
    string ModelVersion,
    string? SubCategoryCode,
    double Confidence,
    string? SafetyOverrideCode,
    // The top 3 the analyser considered - what the operator picks from in the triage queue.
    IReadOnlyList<SuggestionDto> Suggestions);

public record SuggestionDto(string SubCategoryCode, string NameGu, double Confidence);

/// <summary>A complaint filed by voice: the ticket, plus how the speech was turned into text.</summary>
public record VoiceTicketDto(
    TicketDetailDto Ticket,
    string Transcript,
    string TranscriptEngine,
    double TranscriptConfidence,
    // True when no speech engine is configured and a sample transcript was used instead -
    // the screen must say so, the audio was not actually listened to.
    bool TranscriptIsDemo);

/// <summary>
/// The public status page (CLAUDE.md section 8, screen 6). Deliberately contains no personal
/// data at all - no mobile number, no name, not even a masked one.
/// </summary>
public record PublicTicketStatusDto(
    string TicketNo,
    string Status,
    string StatusGu,
    string? CategoryNameGu,
    string? SubCategoryNameGu,
    string? VillageNameGu,
    DateTimeOffset CreatedAt,
    DateTimeOffset? DueAt,
    DateTimeOffset? ResolvedAt,
    IReadOnlyList<PublicTimelineEntryDto> Timeline);

public record PublicTimelineEntryDto(string Type, string? Note, DateTimeOffset At);

// ---------------------------------------------------------------- masters

public record SubCategoryDto(
    string Code,
    string NameGu,
    string NameEn,
    string CategoryCode,
    string CategoryNameGu,
    string DefaultPriority,
    string? RoutingLevel,
    string? BranchCode,
    int? SlaDays);

public record VillageDto(
    Guid Id,
    string Code,
    string NameGu,
    string NameEn,
    string? GramPanchayatNameGu,
    string? TalukaNameGu,
    bool IsSample)
{
    // Added for the citizen app's village picker (English toggle). Init-only, so existing
    // positional uses of this record are unchanged.
    public string? TalukaCode { get; init; }
    public string? TalukaNameEn { get; init; }
}

// ---------------------------------------------------------------- demo (DEMO_MODE only)

public class FastForwardDto
{
    /// <summary>The ticket to age. Give this or TicketNo.</summary>
    public Guid? TicketId { get; set; }

    /// <summary>e.g. BTD-26-00001 - easier to type in a demo than a GUID.</summary>
    public string? TicketNo { get; set; }

    /// <summary>How much of the SLA should have been used: 50 (reminder), 80 (warning, amber) or 100 (breach, red).</summary>
    public int Percent { get; set; } = 50;

    /// <summary>With Percent = 100: how many working days past the deadline. 3 triggers escalation L2.</summary>
    public int WorkingDaysPastDeadline { get; set; }
}

public record FastForwardResultDto(
    string TicketNo,
    string Status,
    string SlaStage,
    int EscalationLevel,
    int PercentUsed,
    string DueState,
    DateTimeOffset? DueAt,
    DateTimeOffset? NextCheckAt,
    // What the escalation check did as a result of this fast-forward.
    IReadOnlyList<string> RungsFired,
    IReadOnlyList<TicketEventDto> NewEvents);

public record DemoResetResultDto(
    int TicketsDeleted,
    int CitizensDeleted,
    int EventsDeleted,
    string Message);

/// <summary>One row of the demo panel's "SMS and push log".</summary>
public record DemoNotificationDto(
    Guid Id,
    DateTimeOffset CreatedAt,
    DateTimeOffset? SentAt,
    string Channel,
    string TemplateKey,
    string? BodyGu,
    string? BodyEn,
    string? ToMasked,
    string? Provider,
    string Status,
    int Attempt,
    string? Error,
    string? TicketNo,
    string Audience,
    // Gujarati SMS is Unicode: 70 characters per segment.
    int? SmsSegments);
