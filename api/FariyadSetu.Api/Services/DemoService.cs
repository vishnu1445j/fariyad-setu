using System.Text.Json;
using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Services;

public record FastForwardResult(Ticket Ticket, IReadOnlyList<EscalationStep> Steps, DateTimeOffset Since);

public record ResetResult(int Tickets, int Citizens, int Events);

/// <summary>
/// Demo-only controls (CLAUDE.md section 12, step 5). Never registered as reachable unless
/// DEMO_MODE=true - the controller answers 404 otherwise.
///
/// Fast-forward does not fake an escalation. It moves the ticket's SLA window into the
/// past, exactly as if the complaint had been filed earlier, and then runs the real
/// escalation check. What the jury sees fire is the production code path, not a mock-up.
/// </summary>
public interface IDemoService
{
    Task<FastForwardResult> FastForwardAsync(Guid ticketId, int percent, int workingDaysPastDeadline, CancellationToken ct = default);
    Task<ResetResult> ResetAsync(CancellationToken ct = default);
}

public class DemoService : IDemoService
{
    private readonly AppDbContext _db;
    private readonly ISlaClock _clock;
    private readonly IWorkingDayCalculator _workingDays;
    private readonly IEscalationService _escalation;
    private readonly DataSeeder _seeder;
    private readonly IDashboardService _dashboard;
    private readonly TimeProvider _time;
    private readonly ILogger<DemoService> _log;

    public DemoService(
        AppDbContext db, ISlaClock clock, IWorkingDayCalculator workingDays,
        IEscalationService escalation, DataSeeder seeder, IDashboardService dashboard,
        TimeProvider time, ILogger<DemoService> log)
    {
        _db = db;
        _clock = clock;
        _workingDays = workingDays;
        _escalation = escalation;
        _seeder = seeder;
        _dashboard = dashboard;
        _time = time;
        _log = log;
    }

    public async Task<FastForwardResult> FastForwardAsync(
        Guid ticketId, int percent, int workingDaysPastDeadline, CancellationToken ct = default)
    {
        var ticket = await _db.Tickets.FirstOrDefaultAsync(t => t.Id == ticketId, ct)
            ?? throw new NotFoundException($"Ticket {ticketId} not found.");

        if (ticket.DueAt is not { } due)
        {
            throw new ValidationFailedException(
                "This ticket has no deadline yet - it is still in triage. Classify it first.");
        }
        if (StatusMachine.IsClosedState(ticket.Status))
        {
            throw new ValidationFailedException("This ticket is already finished; there is no clock to move.");
        }
        if (ticket.PausedAt is not null)
        {
            throw new ValidationFailedException(
                "The clock is paused while we wait for the citizen. Record their reply first.");
        }
        if (percent is < 1 or > 100)
        {
            throw new ValidationFailedException("Percent must be between 1 and 100. Use 50, 80 or 100.");
        }
        if (workingDaysPastDeadline is < 0 or > 30)
        {
            throw new ValidationFailedException("WorkingDaysPastDeadline must be between 0 and 30.");
        }

        var now = _time.GetUtcNow();
        var start = ticket.SlaStartedAt ?? ticket.CreatedAt;
        var window = due - start;

        DateTimeOffset newDue;
        string label;

        if (workingDaysPastDeadline > 0)
        {
            // Find the most recent working day whose end, plus N working days, is already
            // behind us. That is where the deadline has to sit for "breach + N" to be true now.
            var date = IndiaTime.DateOf(now);
            newDue = due;
            for (var i = 0; i < 90; i++)
            {
                date = date.AddDays(-1);
                if (!await _workingDays.IsWorkingDayAsync(date, ct)) continue;

                var candidate = IndiaTime.EndOfDayUtc(date);
                if (await _workingDays.AddWorkingDaysAsync(candidate, workingDaysPastDeadline, ct) < now)
                {
                    newDue = candidate;
                    break;
                }
            }
            label = $"મુદત વીત્યાને {workingDaysPastDeadline} કામકાજના દિવસ";
        }
        else
        {
            // Put "now" just past the requested share of the window (a minute past, so the
            // threshold comparison is unambiguous).
            var newStart = now - window * (percent / 100.0) - TimeSpan.FromMinutes(1);
            newDue = newStart + window;
            label = $"{percent}%";
        }

        // Only ever move the clock forward. Asking for 50% on a ticket already at 80% does nothing.
        var shift = due - newDue;
        if (shift > TimeSpan.Zero)
        {
            ticket.DueAt = newDue;
            ticket.SlaStartedAt = start - shift;
            // Keep the record coherent: a ticket cannot have started its SLA before it existed.
            ticket.CreatedAt -= shift;

            // Written to the audit trail on purpose. Nobody reading this ticket later should
            // mistake a demo-aged deadline for a real one.
            _db.TicketEvents.Add(new TicketEvent
            {
                TicketId = ticket.Id,
                Type = TicketEventType.RemarkAdded,
                ActorKind = ActorKind.System,
                Note = $"ડેમો: ઘડિયાળ આગળ વધારી ({label})",
                DataJson = JsonSerializer.Serialize(new
                {
                    demo = true,
                    percent,
                    workingDaysPastDeadline,
                    shiftedHours = Math.Round(shift.TotalHours, 1)
                }),
                CreatedAt = now.AddMilliseconds(-5)
            });
        }

        await _clock.ScheduleNextCheckAsync(ticket, ct);
        await _db.SaveChangesAsync(ct);

        _log.LogWarning("DEMO fast-forward {TicketNo} to {Label} (clock moved {Hours:0.#} h)",
            ticket.TicketNo, label, Math.Max(0, shift.TotalHours));

        // The real check, not a simulation of one.
        var steps = await _escalation.CheckTicketAsync(ticket.Id, ct);

        // So the dashboard shows the change now, not at the next 10-minute refresh.
        await _dashboard.RefreshAsync(ct);

        return new FastForwardResult(ticket, steps, now.AddMilliseconds(-10));
    }

    public async Task<ResetResult> ResetAsync(CancellationToken ct = default)
    {
        var tickets = await _db.Tickets.CountAsync(ct);
        var citizens = await _db.Citizens.CountAsync(ct);
        var events = await _db.TicketEvents.CountAsync(ct);

        _log.LogWarning("DEMO reset: deleting {Tickets} ticket(s), {Citizens} citizen(s), {Events} event(s)",
            tickets, citizens, events);

        if (_db.Database.IsRelational())
        {
            // Children first. One transaction, so a failed reset leaves everything as it was.
            await using var tx = await _db.Database.BeginTransactionAsync(ct);

            // ticket_event is append-only at the database level (migration AuditAppendOnly).
            // This lifts that for THIS transaction only - SET LOCAL ends with the commit.
            await _db.Database.ExecuteSqlRawAsync("SET LOCAL fariyad.allow_reset = 'on'", ct);

            await _db.Notifications.ExecuteDeleteAsync(ct);
            await _db.PushSubscriptions.ExecuteDeleteAsync(ct);
            await _db.ChatMessages.ExecuteDeleteAsync(ct);
            await _db.Feedbacks.ExecuteDeleteAsync(ct);
            await _db.TicketEmbeddings.ExecuteDeleteAsync(ct);
            await _db.AiPredictions.ExecuteDeleteAsync(ct);
            await _db.Attachments.ExecuteDeleteAsync(ct);
            await _db.TicketEvents.ExecuteDeleteAsync(ct);
            // Duplicates point at other tickets; clear the links or the delete is refused.
            await _db.Tickets.Where(t => t.DuplicateOfId != null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.DuplicateOfId, (Guid?)null), ct);
            await _db.Tickets.ExecuteDeleteAsync(ct);
            await _db.Citizens.ExecuteDeleteAsync(ct);
            // Numbering starts again at BTD-YY-00001, so every rehearsal looks the same.
            await _db.TicketSequences.ExecuteDeleteAsync(ct);

            await tx.CommitAsync(ct);
        }
        else
        {
            // In-memory provider (tests) has no bulk delete.
            _db.Notifications.RemoveRange(_db.Notifications);
            _db.PushSubscriptions.RemoveRange(_db.PushSubscriptions);
            _db.ChatMessages.RemoveRange(_db.ChatMessages);
            _db.Feedbacks.RemoveRange(_db.Feedbacks);
            _db.TicketEmbeddings.RemoveRange(_db.TicketEmbeddings);
            _db.AiPredictions.RemoveRange(_db.AiPredictions);
            _db.Attachments.RemoveRange(_db.Attachments);
            _db.TicketEvents.RemoveRange(_db.TicketEvents);
            _db.Tickets.RemoveRange(_db.Tickets);
            _db.Citizens.RemoveRange(_db.Citizens);
            _db.TicketSequences.RemoveRange(_db.TicketSequences);
            await _db.SaveChangesAsync(ct);
        }

        _db.ChangeTracker.Clear();

        // Masters back to what /data says, in case a rehearsal edited a rule or an officer.
        await _seeder.SeedAsync(ct);
        await _dashboard.RefreshAsync(ct);

        return new ResetResult(tickets, citizens, events);
    }
}
