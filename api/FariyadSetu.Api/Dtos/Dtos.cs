using System.ComponentModel.DataAnnotations;
using FariyadSetu.Api.Domain;

namespace FariyadSetu.Api.Dtos;

// ---------------------------------------------------------------- auth

public record LoginRequest(string Username, string Password);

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
    string MobileMasked);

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
    string CitizenMobileMasked);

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
    AiPredictionDto? AiPrediction,
    IReadOnlyList<TicketEventDto> Timeline,
    IReadOnlyList<string> AllowedNextStatuses);

public record AiPredictionDto(
    string Engine,
    string ModelVersion,
    string? SubCategoryCode,
    double Confidence,
    string? SafetyOverrideCode);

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
    bool IsSample);
