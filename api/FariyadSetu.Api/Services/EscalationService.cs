using System.Text.Json;
using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Services;

/// <summary>One rung of the ladder that fired for a ticket during a check.</summary>
public record EscalationStep(
    SlaStage Stage,
    IReadOnlyList<Guid> NotifiedOfficerIds,
    // True when the rung was only recorded because a later one fired in the same check.
    bool CaughtUp);

public interface IEscalationService
{
    /// <summary>Checks every ticket whose next_check_at has passed. Returns how many rungs fired.</summary>
    Task<int> SweepAsync(CancellationToken ct = default);

    /// <summary>Checks one ticket right now, regardless of next_check_at. Used by /demo/fast-forward.</summary>
    Task<IReadOnlyList<EscalationStep>> CheckTicketAsync(Guid ticketId, CancellationToken ct = default);
}

/// <summary>
/// The escalation ladder from CLAUDE.md section 4:
///
///   50% of SLA used        reminder                 -> assigned officer
///   80% used               warning, ticket amber    -> officer + branch head
///   deadline passed        escalation L1, red       -> TDO
///   + 3 working days       escalation L2            -> DDO
///
/// Each rung fires once per SLA run and writes a ticket_event row. A Hangfire job calls
/// SweepAsync every 15 minutes; it only touches tickets whose next_check_at has passed, so
/// the sweep stays cheap however many tickets are open.
///
/// If the checker was not running for a while and a ticket has passed several rungs, every
/// one is still written to the audit trail - but only the highest sends a notification.
/// Nobody needs a "half your time is gone" reminder about a ticket that is already overdue.
/// </summary>
public class EscalationService : IEscalationService
{
    private const int BatchSize = 200;

    private readonly AppDbContext _db;
    private readonly ISlaClock _clock;
    private readonly ITicketEventBus _bus;
    private readonly TimeProvider _time;
    private readonly ILogger<EscalationService> _log;

    public EscalationService(
        AppDbContext db, ISlaClock clock, ITicketEventBus bus, TimeProvider time,
        ILogger<EscalationService> log)
    {
        _db = db;
        _clock = clock;
        _bus = bus;
        _time = time;
        _log = log;
    }

    public async Task<int> SweepAsync(CancellationToken ct = default)
    {
        var now = _time.GetUtcNow();

        var dueIds = await _db.Tickets
            .Where(t => t.NextCheckAt != null && t.NextCheckAt <= now)
            .Where(t => t.Status != TicketStatus.Resolved && t.Status != TicketStatus.Closed)
            .Where(t => t.PausedAt == null)
            .OrderBy(t => t.NextCheckAt)
            .Select(t => t.Id)
            .Take(BatchSize)
            .ToListAsync(ct);

        var fired = 0;
        foreach (var id in dueIds)
        {
            try
            {
                fired += (await CheckTicketAsync(id, ct)).Count;
            }
            catch (Exception ex)
            {
                // One bad ticket must not stop the rest of the district being checked.
                _log.LogError(ex, "Escalation check failed for ticket {TicketId}", id);
            }
        }

        if (dueIds.Count > 0)
        {
            _log.LogInformation("Escalation sweep: {Tickets} ticket(s) due, {Fired} rung(s) fired",
                dueIds.Count, fired);
        }
        return fired;
    }

    public async Task<IReadOnlyList<EscalationStep>> CheckTicketAsync(Guid ticketId, CancellationToken ct = default)
    {
        var ticket = await _db.Tickets.FirstOrDefaultAsync(t => t.Id == ticketId, ct)
            ?? throw new NotFoundException($"Ticket {ticketId} not found.");

        var now = _time.GetUtcNow();

        // Finished work has no deadline to miss, and a paused clock cannot run out.
        if (StatusMachine.IsClosedState(ticket.Status) ||
            StatusMachine.IsClockPaused(ticket.Status) ||
            ticket.PausedAt is not null ||
            ticket.DueAt is null)
        {
            return Array.Empty<EscalationStep>();
        }

        // Which rungs have come due since we last looked?
        var reached = new List<SlaStage>();
        var stage = ticket.SlaStage;
        while (stage < SlaStage.BreachedL2)
        {
            var next = stage + 1;
            var at = await _clock.ThresholdAtAsync(ticket, next, ct);
            if (at is null || now < at.Value) break;

            reached.Add(next);
            stage = next;
        }

        if (reached.Count == 0)
        {
            // Nothing due - but make sure the job looks again at the right moment.
            await _clock.ScheduleNextCheckAsync(ticket, ct);
            await _db.SaveChangesAsync(ct);
            return Array.Empty<EscalationStep>();
        }

        var people = await ResolvePeopleAsync(ticket, ct);
        var percentUsed = Math.Round(SlaClock.FractionUsed(ticket, now) * 100);
        var steps = new List<EscalationStep>();
        var changes = new List<TicketChanged>();

        for (var i = 0; i < reached.Count; i++)
        {
            var rung = reached[i];
            var isLatest = i == reached.Count - 1;
            var notify = isLatest ? TargetsFor(rung, people) : Array.Empty<Guid>();

            ticket.SlaStage = rung;
            if (rung == SlaStage.BreachedL1) ticket.EscalationLevel = 1;
            if (rung == SlaStage.BreachedL2) ticket.EscalationLevel = 2;

            var (eventType, kind, template, note) = Describe(rung, ticket);

            _db.TicketEvents.Add(new TicketEvent
            {
                TicketId = ticket.Id,
                Type = eventType,
                ActorKind = ActorKind.System,
                Note = isLatest ? note : note + " (મોડેથી નોંધાયું)",
                DataJson = JsonSerializer.Serialize(new
                {
                    stage = rung.ToString(),
                    escalationLevel = ticket.EscalationLevel,
                    percentUsed,
                    notifiedOfficers = notify.Count,
                    caughtUp = !isLatest
                }),
                // A millisecond apart so the timeline keeps the rungs in ladder order.
                CreatedAt = now.AddMilliseconds(i)
            });

            steps.Add(new EscalationStep(rung, notify, CaughtUp: !isLatest));

            if (isLatest)
            {
                changes.Add(new TicketChanged(
                    ticket.Id, ticket.TicketNo, kind, null, null, ticket.SlaStage, ticket.EscalationLevel,
                    template, notify,
                    // The citizen hears about it once the deadline is actually missed.
                    NotifyCitizen: rung >= SlaStage.BreachedL1,
                    note, now));
            }
        }

        await _clock.ScheduleNextCheckAsync(ticket, ct);
        await _db.SaveChangesAsync(ct);

        // Publish only after the database has the change, so nobody is told about something
        // that then fails to save.
        foreach (var change in changes) _bus.Publish(change);

        _log.LogInformation("{TicketNo}: {Rungs} at {Percent}% of SLA used",
            ticket.TicketNo, string.Join(" -> ", reached), percentUsed);

        return steps;
    }

    private static (TicketEventType Type, string Kind, string Template, string Note) Describe(SlaStage rung, Ticket ticket)
    {
        var due = ticket.DueAt is { } d ? IndiaTime.ToIst(d).ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture) : "-";

        return rung switch
        {
            SlaStage.Reminder50 => (TicketEventType.SlaReminder, "sla_reminder", "officer_reminder_50",
                $"અડધો સમય વીતી ગયો - અધિકારીને સ્મરણપત્ર. છેલ્લી તારીખ {due}"),

            SlaStage.Warning80 => (TicketEventType.SlaWarning, "sla_warning", "officer_warning_80",
                $"80% સમય વીતી ગયો - અધિકારી અને શાખા વડાને ચેતવણી. છેલ્લી તારીખ {due}"),

            SlaStage.BreachedL1 => (TicketEventType.Escalated, "escalation_l1", "escalation_l1_tdo",
                "સમયમર્યાદા વીતી ગઈ - તાલુકા વિકાસ અધિકારીને જાણ કરાઈ (L1)"),

            SlaStage.BreachedL2 => (TicketEventType.Escalated, "escalation_l2", "escalation_l2_ddo",
                $"સમયમર્યાદા વીત્યાને {SlaClock.L2WorkingDaysAfterBreach} કામકાજના દિવસ થયા - જિલ્લા વિકાસ અધિકારીને જાણ કરાઈ (L2)"),

            _ => throw new ArgumentOutOfRangeException(nameof(rung), rung, "Not a rung of the ladder.")
        };
    }

    private static IReadOnlyList<Guid> TargetsFor(SlaStage rung, People people)
    {
        var ids = rung switch
        {
            SlaStage.Reminder50 => new[] { people.Officer },
            SlaStage.Warning80 => new[] { people.Officer, people.BranchHead },
            SlaStage.BreachedL1 => new[] { people.Tdo },
            SlaStage.BreachedL2 => new[] { people.Ddo },
            _ => Array.Empty<Guid?>()
        };
        return ids.Where(id => id is not null).Select(id => id!.Value).Distinct().ToList();
    }

    private record People(Guid? Officer, Guid? BranchHead, Guid? Tdo, Guid? Ddo);

    /// <summary>
    /// Who is who for this ticket.
    ///
    /// "Branch head" is not defined in the problem statement. We take it to be whoever holds
    /// the same branch one level up - the taluka water officer for a Talati's water ticket,
    /// the district officer for a taluka one - falling back to the TDO. That is open question
    /// 3.4 in docs/open-questions.md.
    /// </summary>
    private async Task<People> ResolvePeopleAsync(Ticket ticket, CancellationToken ct)
    {
        var jurisdictions = await _db.Jurisdictions.AsNoTracking()
            .Select(j => new { j.Id, j.ParentId, j.Level })
            .ToListAsync(ct);
        var byId = jurisdictions.ToDictionary(j => j.Id);

        // The chain from where the work sits up to the district, nearest first.
        List<Guid> ChainFrom(Guid? startId)
        {
            var chain = new List<Guid>();
            var current = startId;
            var guard = 0;
            while (current is not null && byId.TryGetValue(current.Value, out var node) && guard++ < 10)
            {
                chain.Add(node.Id);
                current = node.ParentId;
            }
            return chain;
        }

        var workChain = ChainFrom(ticket.AssignedJurisdictionId);
        // A district-level ticket has no taluka above it, so the village decides whose TDO it is.
        var villageChain = ChainFrom(ticket.VillageId);

        var officers = await _db.Officers.AsNoTracking()
            .Where(o => o.IsActive)
            .Select(o => new { o.Id, o.Role, o.BranchId, o.JurisdictionId })
            .ToListAsync(ct);

        Guid? talukaId = workChain.Concat(villageChain)
            .Where(id => byId[id].Level == JurisdictionLevel.Taluka)
            .Select(id => (Guid?)id)
            .FirstOrDefault();

        var tdo = talukaId is null
            ? null
            : officers.FirstOrDefault(o => o.Role == OfficerRole.Tdo && o.JurisdictionId == talukaId)?.Id;

        var ddo = officers.FirstOrDefault(o => o.Role == OfficerRole.Ddo)?.Id;

        Guid? branchHead = null;
        if (ticket.AssignedBranchId is not null)
        {
            foreach (var parentId in workChain.Skip(1))
            {
                branchHead = officers.FirstOrDefault(o =>
                    o.JurisdictionId == parentId &&
                    o.BranchId == ticket.AssignedBranchId &&
                    o.Id != ticket.AssignedOfficerId)?.Id;
                if (branchHead is not null) break;
            }
        }
        branchHead ??= tdo ?? ddo;

        return new People(ticket.AssignedOfficerId, branchHead, tdo ?? ddo, ddo);
    }
}
