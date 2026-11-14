using System.Text.Json;
using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Services;

public record CreateTicketRequest(
    string Text,
    string Mobile,
    string? CitizenNameGu,
    string? VillageCode,
    Guid? VillageId,
    string? SubCategoryCode,
    TicketChannel Channel,
    string? SwagatRef,
    // Citizen app only: where the phone was (if shared), and the app's own id for this
    // complaint so a resend from the offline queue is recognised (Ticket.ClientRef).
    GeoPoint? Location = null,
    string? ClientRef = null,
    // Citizen app only: the citizen said the AI's subject is wrong - a person must decide.
    bool CitizenAskedReview = false);

public record GeoPoint(double Lat, double Lng, double? AccuracyM);

public record TicketActionRequest(
    string Action,
    string? Note,
    string? BranchCode,
    string? Question,
    string? Remark);

public interface ITicketService
{
    Task<Ticket> CreateAsync(CreateTicketRequest request, CancellationToken ct = default);
    Task<Ticket> ApplyActionAsync(Guid ticketId, Officer actor, TicketActionRequest request, CancellationToken ct = default);
    Task<Ticket> TriageAsync(Guid ticketId, string subCategoryCode, Officer actor, CancellationToken ct = default);
    Task<Ticket> AddFeedbackAsync(Guid ticketId, bool isSatisfied, int? rating, string? comment, CancellationToken ct = default);

    /// <summary>
    /// The citizen wrote or spoke in a ticket's chat. If the office was waiting for them, this
    /// is their answer: the ticket goes back to InProgress and the SLA clock restarts.
    /// </summary>
    Task<Ticket> CitizenReplyAsync(Guid ticketId, string text, CancellationToken ct = default);
}

/// <summary>
/// Everything that happens to a ticket goes through here, so three rules hold everywhere:
///   - no status changes without the transition table agreeing
///   - no change without a ticket_event row recording it
///   - no event on the bus until the database has saved the change it describes
/// </summary>
public class TicketService : ITicketService
{
    /// <summary>A citizen may say "not resolved" for this long after the work was reported done.</summary>
    public const int ReopenWindowDays = 7;

    /// <summary>
    /// At most this many complaints from one mobile number per day (Indian calendar day), on
    /// every channel. Stops a script, or one angry person, from flooding an officer's queue;
    /// a genuine sixth problem can wait for tomorrow or be raised at the GP office.
    /// </summary>
    public const int MaxComplaintsPerNumberPerDay = 5;

    private readonly AppDbContext _db;
    private readonly IRoutingEngine _routing;
    private readonly ITicketNumberGenerator _numbers;
    private readonly ISlaClock _sla;
    private readonly IComplaintAnalyzer _analyzer;
    private readonly IDuplicateDetector _duplicates;
    private readonly IFieldProtector _protector;
    private readonly ITicketEventBus _bus;
    private readonly ILogger<TicketService> _log;
    private readonly TimeProvider _time;

    /// <summary>Events waiting for SaveChanges to succeed before they are published.</summary>
    private readonly List<TicketChanged> _pending = new();

    public TicketService(
        AppDbContext db,
        IRoutingEngine routing,
        ITicketNumberGenerator numbers,
        ISlaClock sla,
        IComplaintAnalyzer analyzer,
        IDuplicateDetector duplicates,
        IFieldProtector protector,
        ITicketEventBus bus,
        ILogger<TicketService> log,
        TimeProvider time)
    {
        _db = db;
        _routing = routing;
        _numbers = numbers;
        _sla = sla;
        _analyzer = analyzer;
        _duplicates = duplicates;
        _protector = protector;
        _bus = bus;
        _log = log;
        _time = time;
    }

    public async Task<Ticket> CreateAsync(CreateTicketRequest request, CancellationToken ct = default)
    {
        var now = _time.GetUtcNow();

        var citizen = await FindOrCreateCitizenAsync(request.Mobile, request.CitizenNameGu, ct);

        var dayStart = IndiaTime.StartOfDayUtc(IndiaTime.DateOf(now));
        var today = await _db.Tickets.CountAsync(t => t.CitizenId == citizen.Id && t.CreatedAt >= dayStart, ct);
        if (today >= MaxComplaintsPerNumberPerDay)
        {
            throw new RateLimitedException(
                $"This number has already filed {MaxComplaintsPerNumberPerDay} complaints today. Please try again tomorrow, or visit the Gram Panchayat office.");
        }

        var analysis = await _analyzer.AnalyzeAsync(
            new ComplaintAnalysisRequest(request.Text, request.SubCategoryCode, request.VillageCode), ct);

        // The caller's village wins; otherwise one the analyser is sure of (it only offers a
        // village it matched unambiguously); otherwise none, and the operator decides.
        var village = await ResolveVillageAsync(request.VillageId, request.VillageCode, ct)
                      ?? await FindVillageQuietlyAsync(analysis.VillageCode, ct);

        var ticket = new Ticket
        {
            TicketNo = await _numbers.NextAsync(now, ct),
            CitizenId = citizen.Id,
            Channel = request.Channel,
            TextOriginal = request.Text,
            // Differs from the original only when the complaint arrived Romanised.
            TextGu = string.IsNullOrWhiteSpace(analysis.TextGu) ? request.Text : analysis.TextGu,
            SummaryGu = analysis.SummaryGu,
            SummaryEn = analysis.SummaryEn,
            VillageId = village?.Id,
            SwagatRef = request.SwagatRef,
            GpsLat = request.Location?.Lat,
            GpsLng = request.Location?.Lng,
            GpsAccuracyM = request.Location?.AccuracyM,
            ClientRef = string.IsNullOrWhiteSpace(request.ClientRef) ? null : request.ClientRef.Trim(),
            CitizenAskedReview = request.CitizenAskedReview,
            Status = TicketStatus.New,
            CreatedAt = now
        };

        _db.Tickets.Add(ticket);

        AddEvent(ticket, TicketEventType.Created, null, TicketStatus.New, ActorKind.Citizen, null,
            $"ફરિયાદ નોંધાઈ ({request.Channel})");

        Queue(ticket, "created", null, TicketStatus.New, "ticket_registered",
            notifyOfficers: Array.Empty<Guid>(), notifyCitizen: true, "ફરિયાદ નોંધાઈ");

        var subCategory = analysis.SubCategoryCode is null
            ? null
            : await _db.SubCategories.FirstOrDefaultAsync(s => s.Code == analysis.SubCategoryCode, ct);

        if (subCategory is null && analysis.SubCategoryCode is not null)
        {
            _log.LogWarning("Analyser returned unknown sub-category {Code}", analysis.SubCategoryCode);
        }

        _db.AiPredictions.Add(new AiPrediction
        {
            TicketId = ticket.Id,
            ModelVersion = analysis.ModelVersion,
            Engine = analysis.Engine,
            CategoryCode = subCategory is null ? null : (await _db.Categories.FirstAsync(c => c.Id == subCategory.CategoryId, ct)).Code,
            SubCategoryCode = analysis.SubCategoryCode,
            Priority = analysis.Priority,
            Confidence = analysis.Confidence,
            VillageCandidatesJson = analysis.VillageCandidatesJson,
            EntitiesJson = analysis.EntitiesJson,
            SummaryGu = analysis.SummaryGu,
            SummaryEn = analysis.SummaryEn,
            SafetyOverrideCode = analysis.SafetyOverrideCode,
            RawJson = analysis.RawJson,
            CreatedAt = now
        });

        // The confidence rule: sure enough to route, or a human decides. The citizen saying
        // "the subject is wrong" also sends it to a human, however sure the AI was.
        var canRoute = subCategory is not null
                       && village is not null
                       && analysis.Confidence >= ManualComplaintAnalyzer.AutoRouteThreshold
                       && !request.CitizenAskedReview;

        if (canRoute)
        {
            ticket.SubCategoryId = subCategory!.Id;
            AddEvent(ticket, TicketEventType.Classified, null, null, ActorKind.System, null,
                $"{subCategory.NameGu} ({analysis.Engine}, confidence {analysis.Confidence:0.00})");

            await RouteAndAssignAsync(ticket, subCategory.Id, village!.Id, analysis.Priority, ActorKind.System, null, ct);
            await CheckForDuplicateAsync(ticket, ct);
        }
        else
        {
            MoveTo(ticket, TicketStatus.Triage, ActorKind.System, null,
                request.CitizenAskedReview
                    ? "નાગરિકે કહ્યું AI નો વિષય ખોટો છે - ઓપરેટર સાચો વિભાગ નક્કી કરે"
                    : village is null
                        ? "ગામ નક્કી થઈ શક્યું નથી - ઓપરેટર ચકાસે"
                        : $"વિશ્વાસ ઓછો ({analysis.Confidence:0.00}) - ઓપરેટર ચકાસે");
        }

        await SaveAndPublishAsync(ct);

        _log.LogInformation("Ticket {TicketNo} created, status {Status}, officer {Officer}",
            ticket.TicketNo, ticket.Status, ticket.AssignedOfficerId);

        return ticket;
    }

    public async Task<Ticket> TriageAsync(Guid ticketId, string subCategoryCode, Officer actor, CancellationToken ct = default)
    {
        var ticket = await LoadAsync(ticketId, ct);

        if (ticket.Status != TicketStatus.Triage && ticket.Status != TicketStatus.New)
        {
            throw new InvalidStatusTransitionException(ticket.Status, TicketStatus.Assigned);
        }

        var subCategory = await _db.SubCategories.FirstOrDefaultAsync(s => s.Code == subCategoryCode, ct)
            ?? throw new NotFoundException($"Sub-category '{subCategoryCode}' does not exist.");

        if (ticket.VillageId is null)
        {
            throw new ValidationFailedException("The ticket has no village, so it cannot be routed.");
        }

        ticket.SubCategoryId = subCategory.Id;
        AddEvent(ticket, TicketEventType.Classified, null, null, ActorKind.Officer, actor.Id,
            $"ઓપરેટરે વિષય નક્કી કર્યો: {subCategory.NameGu}");

        // Any priority the AI found (a safety word, say) still applies after a human classifies.
        var aiPriority = await _db.AiPredictions.AsNoTracking()
            .Where(p => p.TicketId == ticket.Id)
            .OrderByDescending(p => p.CreatedAt)
            .Select(p => p.Priority)
            .FirstOrDefaultAsync(ct);

        await RouteAndAssignAsync(ticket, subCategory.Id, ticket.VillageId.Value, aiPriority, ActorKind.Officer, actor.Id, ct);
        await CheckForDuplicateAsync(ticket, ct);

        await SaveAndPublishAsync(ct);
        return ticket;
    }

    public async Task<Ticket> ApplyActionAsync(
        Guid ticketId, Officer actor, TicketActionRequest request, CancellationToken ct = default)
    {
        var ticket = await LoadAsync(ticketId, ct);
        var action = request.Action.Trim().ToLowerInvariant();
        var now = _time.GetUtcNow();

        switch (action)
        {
            case "start":
            case "accept":
                MoveTo(ticket, TicketStatus.InProgress, ActorKind.Officer, actor.Id,
                    request.Note ?? "અધિકારીએ કામ શરૂ કર્યું");
                break;

            case "ask_info":
                MoveTo(ticket, TicketStatus.WaitingForCitizen, ActorKind.Officer, actor.Id,
                    request.Question ?? request.Note ?? "નાગરિક પાસેથી માહિતી માગી");
                AddEvent(ticket, TicketEventType.InfoRequested, null, null, ActorKind.Officer, actor.Id,
                    request.Question);

                // The delay from here on is the citizen's, not the office's.
                _sla.Pause(ticket, now);
                AddEvent(ticket, TicketEventType.ClockPaused, null, null, ActorKind.System, null,
                    "નાગરિકના જવાબની રાહ - સમયમર્યાદાની ઘડિયાળ અટકાવી");
                break;

            case "citizen_replied":
                // An officer recording an answer the citizen gave by phone or in person.
                await ResumeFromCitizenAsync(ticket, request.Note, now, ct);
                break;

            case "forward":
                MoveTo(ticket, TicketStatus.Forwarded, ActorKind.Officer, actor.Id,
                    request.Note ?? "બહારની સંસ્થાને મોકલ્યું");
                break;

            case "resolve":
                if (string.IsNullOrWhiteSpace(request.Remark))
                {
                    throw new ValidationFailedException("A closing remark is required to resolve a ticket.");
                }
                ticket.ResolutionRemark = request.Remark;
                ticket.ResolvedAt = now;
                MoveTo(ticket, TicketStatus.Resolved, ActorKind.Officer, actor.Id, request.Remark);
                _sla.Stop(ticket);
                break;

            case "close":
                ticket.ClosedAt = now;
                MoveTo(ticket, TicketStatus.Closed, ActorKind.Officer, actor.Id,
                    request.Note ?? "ફરિયાદ બંધ કરાઈ");
                _sla.Stop(ticket);
                break;

            case "reopen":
                await ReopenAsync(ticket, ActorKind.Officer, actor.Id, request.Note, ct);
                break;

            case "reroute":
                await RerouteAsync(ticket, request, actor, ct);
                break;

            case "remark":
                if (string.IsNullOrWhiteSpace(request.Note))
                {
                    throw new ValidationFailedException("A remark cannot be empty.");
                }
                AddEvent(ticket, TicketEventType.RemarkAdded, null, null, ActorKind.Officer, actor.Id, request.Note);
                break;

            default:
                throw new ValidationFailedException(
                    $"Unknown action '{request.Action}'. Valid actions: start, ask_info, citizen_replied, " +
                    "forward, resolve, close, reopen, reroute, remark.");
        }

        await SaveAndPublishAsync(ct);
        return ticket;
    }

    public async Task<Ticket> CitizenReplyAsync(Guid ticketId, string text, CancellationToken ct = default)
    {
        var ticket = await LoadAsync(ticketId, ct);
        var now = _time.GetUtcNow();
        var note = text.Length > 500 ? text[..500] + "…" : text;

        if (ticket.Status == TicketStatus.WaitingForCitizen)
        {
            await ResumeFromCitizenAsync(ticket, note, now, ct);
        }
        else
        {
            // Not an answer to a question - still part of the record the officer should see.
            AddEvent(ticket, TicketEventType.RemarkAdded, null, null, ActorKind.Citizen, null, $"નાગરિકનો સંદેશ: {note}");
            Queue(ticket, "citizen_message", ticket.Status, ticket.Status, null,
                ticket.AssignedOfficerId is { } officerId ? new[] { officerId } : Array.Empty<Guid>(),
                notifyCitizen: false, null);
        }

        await SaveAndPublishAsync(ct);
        return ticket;
    }

    private async Task ResumeFromCitizenAsync(Ticket ticket, string? note, DateTimeOffset now, CancellationToken ct)
    {
        var pausedAt = ticket.PausedAt;
        MoveTo(ticket, TicketStatus.InProgress, ActorKind.Citizen, null, note ?? "નાગરિકે જવાબ આપ્યો");
        AddEvent(ticket, TicketEventType.CitizenReplied, null, null, ActorKind.Citizen, null, note);

        await _sla.ResumeAsync(ticket, now, ct);
        var waited = pausedAt is null ? TimeSpan.Zero : now - pausedAt.Value;
        AddEvent(ticket, TicketEventType.ClockResumed, null, null, ActorKind.System, null,
            $"ઘડિયાળ ફરી શરૂ - નવી છેલ્લી તારીખ {FormatDate(ticket.DueAt)}",
            new { waitedHours = Math.Round(waited.TotalHours, 1) });
    }

    public async Task<Ticket> AddFeedbackAsync(
        Guid ticketId, bool isSatisfied, int? rating, string? comment, CancellationToken ct = default)
    {
        var ticket = await LoadAsync(ticketId, ct);

        if (ticket.Status is not (TicketStatus.Resolved or TicketStatus.Closed))
        {
            throw new ValidationFailedException("Feedback can only be given once the work has been reported done.");
        }

        _db.Feedbacks.Add(new Feedback
        {
            TicketId = ticket.Id,
            CitizenId = ticket.CitizenId,
            IsSatisfied = isSatisfied,
            Rating = rating,
            Comment = comment,
            CreatedAt = _time.GetUtcNow()
        });

        AddEvent(ticket, TicketEventType.FeedbackReceived, null, null, ActorKind.Citizen, null,
            isSatisfied ? "નાગરિક સંતુષ્ટ 👍" : "નાગરિક અસંતુષ્ટ 👎");

        // A thumbs down inside the window is the citizen saying it is not actually fixed.
        if (!isSatisfied)
        {
            var since = ticket.ResolvedAt ?? ticket.ClosedAt ?? ticket.CreatedAt;
            if ((_time.GetUtcNow() - since).TotalDays <= ReopenWindowDays)
            {
                await ReopenAsync(ticket, ActorKind.Citizen, null, "નાગરિકે કહ્યું કે કામ થયું નથી", ct);
            }
            else
            {
                AddEvent(ticket, TicketEventType.RemarkAdded, null, null, ActorKind.System, null,
                    $"અસંતોષ નોંધાયો, પરંતુ {ReopenWindowDays} દિવસની મુદત વીતી ગઈ હોવાથી ફરિયાદ ફરી ખોલાઈ નથી");
            }
        }

        await SaveAndPublishAsync(ct);
        return ticket;
    }

    // ---------------------------------------------------------------- helpers

    private async Task RouteAndAssignAsync(
        Ticket ticket, Guid subCategoryId, Guid villageId, Priority? priorityOverride,
        ActorKind actorKind, Guid? actorOfficerId, CancellationToken ct)
    {
        var decision = await _routing.RouteAsync(subCategoryId, villageId, ct);

        ticket.RoutingLevel = decision.Level;
        ticket.AssignedBranchId = decision.BranchId;
        ticket.AssignedJurisdictionId = decision.JurisdictionId;
        ticket.AssignedOfficerId = decision.OfficerId;
        // The more urgent of the routing rule and the analyser - so a safety word can raise a
        // P3 subject to P1, but an analyser that under-rates a complaint cannot lower it.
        ticket.Priority = MoreUrgent(decision.Priority, priorityOverride);

        // The clock runs from when the citizen complained, not from when we got round to
        // routing it - time spent in triage is the office's time too.
        await _sla.StartAsync(ticket, ticket.CreatedAt, decision.SlaDays, ct);

        AddEvent(ticket, TicketEventType.Routed, null, null, actorKind, actorOfficerId, decision.Explanation);

        // Always Assigned first. The status table has no New -> Forwarded edge, and that is
        // deliberate: the timeline should show who the complaint was given to before it was
        // passed outside, otherwise a forwarded ticket has no owner in its own history.
        MoveTo(ticket, TicketStatus.Assigned, actorKind, actorOfficerId,
            $"સોંપાઈ - છેલ્લી તારીખ {FormatDate(ticket.DueAt)}");

        // External subjects then go out to the other organisation, keeping their own clock.
        if (decision.Status == TicketStatus.Forwarded)
        {
            MoveTo(ticket, TicketStatus.Forwarded, actorKind, actorOfficerId,
                "બહારની સંસ્થાને મોકલાઈ, મુદત ચાલુ છે");
            AddEvent(ticket, TicketEventType.Forwarded, null, null, actorKind, actorOfficerId,
                decision.Explanation);
        }
    }

    private async Task RerouteAsync(Ticket ticket, TicketActionRequest request, Officer actor, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.BranchCode))
        {
            throw new ValidationFailedException("Re-routing needs the branch it should go to.");
        }
        if (string.IsNullOrWhiteSpace(request.Note))
        {
            throw new ValidationFailedException("Re-routing needs a reason.");
        }

        var branch = await _db.Branches.FirstOrDefaultAsync(b => b.Code == request.BranchCode, ct)
            ?? throw new NotFoundException($"Branch '{request.BranchCode}' does not exist.");

        var wasSecondReroute = ticket.RerouteCount >= 1;
        var decision = await _routing.RerouteAsync(ticket, branch.Id, ct);

        ticket.RerouteCount++;
        ticket.RoutingLevel = decision.Level;
        ticket.AssignedBranchId = decision.BranchId;
        ticket.AssignedJurisdictionId = decision.JurisdictionId;
        ticket.AssignedOfficerId = decision.OfficerId;

        // Re-routing does not buy more time: the deadline the citizen was given stands.
        AddEvent(ticket, TicketEventType.Rerouted, null, null, ActorKind.Officer, actor.Id,
            $"{request.Note} — {decision.Explanation}");

        if (wasSecondReroute)
        {
            AddEvent(ticket, TicketEventType.Escalated, null, null, ActorKind.System, null,
                "બીજી વખત ફેરબદલ - તાલુકા વિકાસ અધિકારીને મોકલાઈ");
        }

        Queue(ticket, "rerouted", ticket.Status, ticket.Status, "officer_assigned",
            decision.OfficerId is { } id ? new[] { id } : Array.Empty<Guid>(),
            notifyCitizen: false, decision.Explanation);
    }

    private async Task ReopenAsync(Ticket ticket, ActorKind actorKind, Guid? actorOfficerId, string? note, CancellationToken ct)
    {
        MoveTo(ticket, TicketStatus.Reopened, actorKind, actorOfficerId, note ?? "ફરિયાદ ફરી ખોલાઈ");

        ticket.ReopenCount++;
        ticket.ResolvedAt = null;
        ticket.ClosedAt = null;

        // Same SLA as the first time round (CLAUDE.md section 4), as a fresh run from now:
        // the ladder starts again from the bottom rung.
        if (ticket.SlaDays is { } slaDays)
        {
            await _sla.StartAsync(ticket, _time.GetUtcNow(), slaDays, ct);
        }

        MoveTo(ticket, TicketStatus.Assigned, ActorKind.System, null,
            $"ફરી સોંપાઈ - છેલ્લી તારીખ {FormatDate(ticket.DueAt)}");
    }

    /// <summary>
    /// Runs the duplicate rule and, if the new complaint is the same problem as an open one in
    /// the same village, links it (CLAUDE.md section 6). The citizen keeps their own ticket
    /// number to track, but the work - officer, deadline, escalation - belongs to the original.
    /// </summary>
    private async Task CheckForDuplicateAsync(Ticket ticket, CancellationToken ct)
    {
        var result = await _duplicates.FindAsync(ticket, ct);

        // Store the vector whether or not it matched: the next complaint is compared with it.
        if (result.Embedding is { Length: > 0 } vector && result.Model is not null)
        {
            _db.TicketEmbeddings.Add(new TicketEmbedding
            {
                TicketId = ticket.Id,
                Embedding = vector,
                Model = result.Model,
                Dimensions = vector.Length,
                CreatedAt = _time.GetUtcNow()
            });
        }

        if (result.ParentId is not { } parentId) return;

        var parent = await _db.Tickets.FirstOrDefaultAsync(t => t.Id == parentId, ct);
        if (parent is null) return;

        ticket.DuplicateOfId = parent.Id;

        // Same desk and same deadline as the original. The copy gets no escalation checks of
        // its own: the original is the one being worked, and it escalates for both.
        ticket.AssignedOfficerId = parent.AssignedOfficerId;
        ticket.AssignedBranchId = parent.AssignedBranchId;
        ticket.AssignedJurisdictionId = parent.AssignedJurisdictionId;
        ticket.RoutingLevel = parent.RoutingLevel;
        ticket.SlaDays = parent.SlaDays;
        ticket.SlaStartedAt = parent.SlaStartedAt;
        ticket.DueAt = parent.DueAt;
        ticket.SlaStage = parent.SlaStage;
        ticket.EscalationLevel = parent.EscalationLevel;
        ticket.NextCheckAt = null;

        // A second report can make the original more urgent, never less.
        var priority = MoreUrgent(parent.Priority, ticket.Priority);
        parent.Priority = priority;
        ticket.Priority = priority;

        var score = result.Score ?? 0;
        AddEvent(ticket, TicketEventType.DuplicateLinked, null, null, ActorKind.System, null,
            $"આ જ વિષયની ફરિયાદ {parent.TicketNo} પહેલેથી નોંધાયેલ છે - તેની સાથે સહ-અરજદાર તરીકે જોડી",
            new { parentTicketNo = parent.TicketNo, cosine = Math.Round(score, 4) });
        AddEvent(parent, TicketEventType.DuplicateLinked, null, null, ActorKind.System, null,
            $"નવો સહ-અરજદાર: ફરિયાદ {ticket.TicketNo}",
            new { duplicateTicketNo = ticket.TicketNo, cosine = Math.Round(score, 4) });

        // The template's {ticket_no} is the ORIGINAL's number - that is the one to follow.
        Queue(ticket, "duplicate_linked", ticket.Status, ticket.Status, "duplicate_linked",
            Array.Empty<Guid>(), notifyCitizen: true, $"linked to {parent.TicketNo}");
    }

    /// <summary>P1 beats P2 beats P3. A null on either side means "no opinion".</summary>
    public static Priority MoreUrgent(Priority a, Priority? b) =>
        b is { } other && other < a ? other : a;

    private async Task<Jurisdiction?> FindVillageQuietlyAsync(string? code, CancellationToken ct) =>
        string.IsNullOrWhiteSpace(code)
            ? null
            : await _db.Jurisdictions.FirstOrDefaultAsync(j => j.Code == code && j.Level == JurisdictionLevel.Village, ct);

    /// <summary>The only place a ticket status ever changes. Refuses anything the table forbids.</summary>
    private void MoveTo(Ticket ticket, TicketStatus to, ActorKind actorKind, Guid? actorOfficerId, string? note)
    {
        var from = ticket.Status;
        StatusMachine.EnsureCanTransition(from, to);

        ticket.Status = to;
        AddEvent(ticket, TicketEventType.StatusChanged, from, to, actorKind, actorOfficerId, note);

        // Who needs to hear: the officer when work lands on their desk, the citizen whenever
        // something they would care about changes.
        var officers = to == TicketStatus.Assigned && ticket.AssignedOfficerId is { } officerId
            ? new[] { officerId }
            : Array.Empty<Guid>();

        Queue(ticket, "status", from, to, TemplateFor(to), officers,
            notifyCitizen: to != TicketStatus.Triage, note);
    }

    /// <summary>Which entry in data/templates.json tells the citizen about this status.</summary>
    private static string? TemplateFor(TicketStatus status) => status switch
    {
        TicketStatus.Assigned => "assigned",
        TicketStatus.InProgress => "in_progress",
        TicketStatus.WaitingForCitizen => "info_requested",
        TicketStatus.Forwarded => "forwarded_external",
        TicketStatus.Resolved => "resolved",
        TicketStatus.Closed => "closed",
        TicketStatus.Reopened => "reopened",
        _ => null
    };

    private void Queue(
        Ticket ticket, string kind, TicketStatus? from, TicketStatus? to, string? template,
        IReadOnlyList<Guid> notifyOfficers, bool notifyCitizen, string? note)
    {
        _pending.Add(new TicketChanged(
            ticket.Id, ticket.TicketNo, kind, from, to, ticket.SlaStage, ticket.EscalationLevel,
            template, notifyOfficers, notifyCitizen, note, _time.GetUtcNow()));
    }

    /// <summary>
    /// Saves, and only then tells the bus. If the save throws, the queued events are dropped
    /// with it - nobody should be notified about a change that never happened.
    /// </summary>
    private async Task SaveAndPublishAsync(CancellationToken ct)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch
        {
            _pending.Clear();
            throw;
        }

        foreach (var change in _pending) _bus.Publish(change);
        _pending.Clear();
    }

    private void AddEvent(
        Ticket ticket, TicketEventType type, TicketStatus? from, TicketStatus? to,
        ActorKind actorKind, Guid? actorOfficerId, string? note, object? data = null)
    {
        _db.TicketEvents.Add(new TicketEvent
        {
            TicketId = ticket.Id,
            Type = type,
            FromStatus = from,
            ToStatus = to,
            ActorKind = actorKind,
            ActorOfficerId = actorOfficerId,
            Note = note,
            DataJson = data is null ? null : JsonSerializer.Serialize(data),
            CreatedAt = _time.GetUtcNow()
        });
    }

    /// <summary>Deadlines are shown as the Indian calendar date, whatever zone the server is in.</summary>
    private static string FormatDate(DateTimeOffset? instant) =>
        instant is null ? "-" : IndiaTime.ToIst(instant.Value).ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);

    private async Task<Ticket> LoadAsync(Guid id, CancellationToken ct) =>
        await _db.Tickets.FirstOrDefaultAsync(t => t.Id == id, ct)
        ?? throw new NotFoundException($"Ticket {id} not found.");

    private async Task<Citizen> FindOrCreateCitizenAsync(string mobile, string? nameGu, CancellationToken ct)
    {
        var protectedMobile = _protector.Protect(mobile);

        var existing = await _db.Citizens.FirstOrDefaultAsync(c => c.MobileHash == protectedMobile.Hash, ct);
        if (existing is not null)
        {
            if (nameGu is not null && existing.NameGu is null)
            {
                existing.NameGu = nameGu;
            }
            return existing;
        }

        var citizen = new Citizen
        {
            NameGu = nameGu,
            MobileEnc = protectedMobile.Cipher,
            MobileHash = protectedMobile.Hash,
            MobileLast4 = protectedMobile.Last4,
            CreatedAt = _time.GetUtcNow()
        };
        _db.Citizens.Add(citizen);
        return citizen;
    }

    private async Task<Jurisdiction?> ResolveVillageAsync(Guid? id, string? code, CancellationToken ct)
    {
        if (id is not null)
        {
            return await _db.Jurisdictions.FirstOrDefaultAsync(j => j.Id == id, ct)
                ?? throw new NotFoundException($"Village {id} not found.");
        }
        if (!string.IsNullOrWhiteSpace(code))
        {
            return await _db.Jurisdictions.FirstOrDefaultAsync(j => j.Code == code, ct)
                ?? throw new NotFoundException($"Village '{code}' not found.");
        }
        return null;
    }
}

public class NotFoundException : Exception
{
    public NotFoundException(string message) : base(message) { }
}

/// <summary>Too many requests from one number - answered with HTTP 429.</summary>
public class RateLimitedException : Exception
{
    public RateLimitedException(string message) : base(message) { }
}

public class ValidationFailedException : Exception
{
    public ValidationFailedException(string message) : base(message) { }
}
