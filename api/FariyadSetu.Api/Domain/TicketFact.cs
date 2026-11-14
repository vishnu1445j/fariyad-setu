namespace FariyadSetu.Api.Domain;

/// <summary>
/// One row per ticket, with everything the DDO dashboard needs already joined in: the
/// village and its taluka, the category, the branch and officer, the latest AI prediction
/// and the latest feedback.
///
/// Read-only. It is the PostgreSQL materialised view mv_ticket_facts (migration
/// DashboardFacts), refreshed every 10 minutes by a Hangfire job and on demand from the
/// dashboard. Nothing here is computed against "now": whether a pending ticket is overdue
/// is decided at query time, so a 10-minute-old snapshot still colours deadlines correctly.
/// </summary>
public class TicketFact
{
    public Guid TicketId { get; set; }
    public string TicketNo { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public TicketChannel Channel { get; set; }
    public TicketStatus Status { get; set; }
    public Priority Priority { get; set; }

    public DateTimeOffset? SlaStartedAt { get; set; }
    public DateTimeOffset? DueAt { get; set; }
    public DateTimeOffset? PausedAt { get; set; }
    public DateTimeOffset? DisposedAt { get; set; }
    public int? SlaDays { get; set; }
    public SlaStage SlaStage { get; set; }
    public int EscalationLevel { get; set; }
    public int ReopenCount { get; set; }
    public bool IsDuplicate { get; set; }
    public bool IsDisposed { get; set; }

    public Guid? VillageId { get; set; }
    public string? VillageCode { get; set; }
    public string? VillageNameGu { get; set; }
    public string? VillageNameEn { get; set; }
    public double? Lat { get; set; }
    public double? Lng { get; set; }

    public string? TalukaCode { get; set; }
    public string? TalukaNameGu { get; set; }
    public string? TalukaNameEn { get; set; }

    public string? CategoryCode { get; set; }
    public string? CategoryNameGu { get; set; }
    public string? CategoryNameEn { get; set; }
    public string? SubCategoryCode { get; set; }
    public string? SubCategoryNameGu { get; set; }
    public string? SubCategoryNameEn { get; set; }

    public string? BranchCode { get; set; }
    public string? BranchNameGu { get; set; }
    public string? BranchNameEn { get; set; }

    public Guid? OfficerId { get; set; }
    public string? OfficerCode { get; set; }
    public string? OfficerNameGu { get; set; }
    public string? OfficerNameEn { get; set; }
    public string? AssignedJurisdictionNameGu { get; set; }

    /// <summary>The citizen's latest 👍 / 👎, if they gave one.</summary>
    public bool? IsSatisfied { get; set; }

    public string? AiEngine { get; set; }
    public double? AiConfidence { get; set; }
    public string? SafetyOverrideCode { get; set; }

    /// <summary>When the view was last refreshed - shown on the dashboard as "data as of".</summary>
    public DateTimeOffset RefreshedAt { get; set; }
}
