using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Dtos;

namespace FariyadSetu.Api.Services;

/// <summary>
/// Turns entities into the shapes the web app and the public page expect.
///
/// One rule runs through all of it: a mobile number leaves the API masked or not at all.
/// </summary>
public static class TicketMapper
{
    /// <summary>Gujarati labels for every status, so the UI never has to translate.</summary>
    public static string StatusGu(TicketStatus status) => status switch
    {
        TicketStatus.New => "નવી",
        TicketStatus.Triage => "ચકાસણી બાકી",
        TicketStatus.Assigned => "સોંપાયેલ",
        TicketStatus.InProgress => "કામ ચાલુ",
        TicketStatus.WaitingForCitizen => "નાગરિકના જવાબની રાહ",
        TicketStatus.Resolved => "કામ પૂર્ણ",
        TicketStatus.Closed => "બંધ",
        TicketStatus.Reopened => "ફરી ખોલેલી",
        TicketStatus.Forwarded => "બહારની સંસ્થાને મોકલેલ",
        _ => status.ToString()
    };

    /// <summary>
    /// The colour on the officer queue. Matches the escalation ladder: amber once 80% of the
    /// SLA is gone, red once the deadline has passed. Computed from the clock rather than
    /// from sla_stage, so the colour is right even between two runs of the escalation job.
    /// </summary>
    public static string DueState(Ticket t, DateTimeOffset now)
    {
        if (StatusMachine.IsClosedState(t.Status)) return "done";
        if (t.DueAt is null) return "none";
        if (t.PausedAt is not null) return "paused";
        if (now > t.DueAt) return "red";

        return SlaClock.FractionUsed(t, now) >= SlaClock.WarningFraction ? "amber" : "green";
    }

    /// <summary>Whole percent of the SLA used; can exceed 100 once overdue.</summary>
    public static int PercentUsed(Ticket t, DateTimeOffset now) =>
        (int)Math.Round(SlaClock.FractionUsed(t, now) * 100);

    public static LabelsDto LabelsOf(Ticket t) => new(
        t.SubCategory?.Category?.Code,
        t.SubCategory?.Category?.NameEn,
        t.SubCategory?.NameEn,
        t.Village?.NameEn,
        t.AssignedBranch?.NameEn,
        t.AssignedOfficer?.NameEn);

    public static TicketListItemDto ToListItem(Ticket t, DateTimeOffset now, IFieldProtector protector) =>
        new(
            t.Id,
            t.TicketNo,
            t.Status.ToString(),
            t.Priority.ToString(),
            t.SubCategory?.Category?.NameGu,
            t.SubCategory?.NameGu,
            t.Village?.NameGu,
            t.AssignedBranch?.NameGu,
            t.CreatedAt,
            t.DueAt,
            DueState(t, now),
            t.EscalationLevel,
            t.DuplicateOfId is not null,
            protector.MaskFromLast4(t.Citizen?.MobileLast4),
            t.SlaStage.ToString(),
            PercentUsed(t, now))
        { Labels = LabelsOf(t), CitizenAskedReview = t.CitizenAskedReview };

    public static TicketDetailDto ToDetail(
        Ticket t, IEnumerable<TicketEvent> events, AiPrediction? prediction,
        string? duplicateOfTicketNo, DateTimeOffset now, IFieldProtector protector) =>
        new(
            t.Id,
            t.TicketNo,
            t.Status.ToString(),
            t.Priority.ToString(),
            t.Channel.ToString(),
            t.TextOriginal,
            t.SummaryGu,
            t.SummaryEn,
            t.SubCategory?.Category?.NameGu,
            t.SubCategory?.Code,
            t.SubCategory?.NameGu,
            t.Village?.NameGu,
            t.Village?.Code,
            t.AssignedBranch?.NameGu,
            t.AssignedOfficer?.NameGu,
            t.RoutingLevel?.ToString(),
            t.SlaDays,
            t.CreatedAt,
            t.DueAt,
            DueState(t, now),
            t.EscalationLevel,
            t.ReopenCount,
            t.RerouteCount,
            duplicateOfTicketNo,
            t.ResolutionRemark,
            protector.MaskFromLast4(t.Citizen?.MobileLast4),
            t.SlaStage.ToString(),
            PercentUsed(t, now),
            t.SlaStartedAt,
            t.PausedAt,
            t.NextCheckAt,
            prediction is null
                ? null
                : new AiPredictionDto(prediction.Engine, prediction.ModelVersion,
                    prediction.SubCategoryCode, prediction.Confidence, prediction.SafetyOverrideCode,
                    SuggestionsFrom(prediction.RawJson)),
            events.Select(ToEvent).ToList(),
            StatusMachine.NextStatuses(t.Status).Select(s => s.ToString()).ToList());

    /// <summary>The analyser's top 3, read back from the raw answer stored in ai_prediction.</summary>
    public static IReadOnlyList<SuggestionDto> SuggestionsFrom(string? rawJson)
    {
        if (string.IsNullOrWhiteSpace(rawJson)) return Array.Empty<SuggestionDto>();
        try
        {
            var ai = System.Text.Json.JsonSerializer.Deserialize<AiAnalyzeResponse>(rawJson, AiClient.Json);
            return ai?.Suggestions?
                       .Select(s => new SuggestionDto(s.SubCategory, s.NameGu, s.Confidence))
                       .ToList()
                   ?? (IReadOnlyList<SuggestionDto>)Array.Empty<SuggestionDto>();
        }
        catch (System.Text.Json.JsonException)
        {
            return Array.Empty<SuggestionDto>();
        }
    }

    public static TicketEventDto ToEvent(TicketEvent e) =>
        new(
            e.Type.ToString(),
            e.FromStatus?.ToString(),
            e.ToStatus?.ToString(),
            e.ActorKind.ToString(),
            e.ActorOfficer?.NameGu,
            e.Note,
            e.CreatedAt);

    /// <summary>
    /// The public view. Only events a citizen should see, and no personal data whatsoever -
    /// no name, no mobile, not even masked.
    /// </summary>
    public static PublicTicketStatusDto ToPublicStatus(Ticket t, IEnumerable<TicketEvent> events)
    {
        var visible = new[]
        {
            TicketEventType.Created, TicketEventType.Classified, TicketEventType.Routed,
            TicketEventType.StatusChanged, TicketEventType.Forwarded, TicketEventType.Escalated,
            TicketEventType.Resolved, TicketEventType.Closed, TicketEventType.Reopened,
            TicketEventType.DuplicateLinked, TicketEventType.InfoRequested,
            TicketEventType.ClockPaused, TicketEventType.ClockResumed
        };

        return new PublicTicketStatusDto(
            t.TicketNo,
            t.Status.ToString(),
            StatusGu(t.Status),
            t.SubCategory?.Category?.NameGu,
            t.SubCategory?.NameGu,
            t.Village?.NameGu,
            t.CreatedAt,
            t.DueAt,
            t.ResolvedAt,
            events.Where(e => visible.Contains(e.Type))
                  .OrderBy(e => e.CreatedAt)
                  .Select(e => new PublicTimelineEntryDto(e.Type.ToString(), e.Note, e.CreatedAt))
                  .ToList());
    }

    public static OfficerDto ToOfficerDto(Officer o, IFieldProtector protector) =>
        new(
            o.Id,
            o.Code,
            o.NameGu,
            o.NameEn,
            o.Role.ToString(),
            o.DesignationGu,
            o.Branch?.Code,
            o.Branch?.NameGu,
            o.Jurisdiction.Code,
            o.Jurisdiction.NameGu,
            o.Jurisdiction.Level.ToString(),
            protector.MaskFromLast4(o.MobileLast4))
        { MustChangePassword = o.MustChangePassword };

    public static OfficerAdminRowDto ToAdminRow(Officer o, IFieldProtector protector) =>
        new(o.Id, o.Code, o.NameGu, o.NameEn, o.Role.ToString(),
            o.Jurisdiction.Code, o.Jurisdiction.NameGu, o.Jurisdiction.Level.ToString(),
            o.Branch?.Code, o.Branch?.NameGu, o.Email, protector.MaskFromLast4(o.MobileLast4),
            o.IsActive, o.IsSample, o.MustChangePassword, o.LockedUntil);
}
