using FariyadSetu.Api.Domain;

namespace FariyadSetu.Api.Services;

/// <summary>
/// The SLA clock for one ticket (CLAUDE.md section 4).
///
/// Three facts live on the ticket: when this SLA run started (sla_started_at), when it is
/// due (due_at), and whether it is paused (paused_at). Everything else - the percentage
/// used, the colour on the queue, when the escalation job should look next - is derived
/// from those three here, so there is exactly one definition of each.
///
///   start    working-day deadline from the holiday table
///   pause    while WaitingForCitizen the clock does not run
///   resume   the whole window slides forward by however long we waited, so the percentage
///            used is exactly what it was when we stopped
///   reopen   a fresh run with the same number of days
/// </summary>
public interface ISlaClock
{
    Task StartAsync(Ticket ticket, DateTimeOffset startedAt, int slaDays, CancellationToken ct = default);
    void Pause(Ticket ticket, DateTimeOffset now);
    Task ResumeAsync(Ticket ticket, DateTimeOffset now, CancellationToken ct = default);

    /// <summary>The work is done - nothing more for the escalation job to check.</summary>
    void Stop(Ticket ticket);

    /// <summary>The instant at which a rung of the ladder comes due for this ticket.</summary>
    Task<DateTimeOffset?> ThresholdAtAsync(Ticket ticket, SlaStage stage, CancellationToken ct = default);

    /// <summary>Sets next_check_at to the next rung the ticket has not reached yet.</summary>
    Task ScheduleNextCheckAsync(Ticket ticket, CancellationToken ct = default);
}

public class SlaClock : ISlaClock
{
    /// <summary>Reminder to the assigned officer.</summary>
    public const double ReminderFraction = 0.50;

    /// <summary>Warning to the officer and the branch head; the ticket turns amber.</summary>
    public const double WarningFraction = 0.80;

    /// <summary>Working days after the deadline at which the DDO is told (escalation L2).</summary>
    public const int L2WorkingDaysAfterBreach = 3;

    private readonly IWorkingDayCalculator _workingDays;

    public SlaClock(IWorkingDayCalculator workingDays) => _workingDays = workingDays;

    public async Task StartAsync(Ticket ticket, DateTimeOffset startedAt, int slaDays, CancellationToken ct = default)
    {
        ticket.SlaStartedAt = startedAt;
        ticket.SlaDays = slaDays;
        ticket.DueAt = await _workingDays.AddWorkingDaysAsync(startedAt, slaDays, ct);
        ticket.SlaStage = SlaStage.None;
        ticket.EscalationLevel = 0;
        ticket.PausedAt = null;

        await ScheduleNextCheckAsync(ticket, ct);
    }

    public void Pause(Ticket ticket, DateTimeOffset now)
    {
        if (ticket.PausedAt is not null) return;    // already paused

        ticket.PausedAt = now;
        ticket.NextCheckAt = null;                  // nothing can come due while we wait
    }

    public async Task ResumeAsync(Ticket ticket, DateTimeOffset now, CancellationToken ct = default)
    {
        if (ticket.PausedAt is null) return;

        var waited = now - ticket.PausedAt.Value;
        if (waited < TimeSpan.Zero) waited = TimeSpan.Zero;

        // Slide the whole window forward by the time spent waiting. Both ends move together,
        // so the share of the SLA already used is unchanged - the citizen's delay costs the
        // office nothing.
        if (ticket.SlaStartedAt is not null) ticket.SlaStartedAt = ticket.SlaStartedAt.Value + waited;

        if (ticket.DueAt is not null)
        {
            // A deadline is always the end of a working day; if sliding it landed on a weekend
            // or a holiday it rolls on to the next one. That can only help the officer.
            ticket.DueAt = await _workingDays.EndOfWorkingDayOnOrAfterAsync(ticket.DueAt.Value + waited, ct);
        }

        ticket.PausedSeconds += (long)waited.TotalSeconds;
        ticket.PausedAt = null;

        await ScheduleNextCheckAsync(ticket, ct);
    }

    public void Stop(Ticket ticket)
    {
        ticket.NextCheckAt = null;
        ticket.PausedAt = null;
    }

    public async Task<DateTimeOffset?> ThresholdAtAsync(Ticket ticket, SlaStage stage, CancellationToken ct = default)
    {
        if (ticket.DueAt is not { } due) return null;

        var start = ticket.SlaStartedAt ?? ticket.CreatedAt;
        var window = due - start;
        if (window < TimeSpan.Zero) window = TimeSpan.Zero;

        return stage switch
        {
            SlaStage.Reminder50 => start + window * ReminderFraction,
            SlaStage.Warning80 => start + window * WarningFraction,
            SlaStage.BreachedL1 => due,
            SlaStage.BreachedL2 => await _workingDays.AddWorkingDaysAsync(due, L2WorkingDaysAfterBreach, ct),
            _ => null
        };
    }

    public async Task ScheduleNextCheckAsync(Ticket ticket, CancellationToken ct = default)
    {
        if (ticket.PausedAt is not null ||
            StatusMachine.IsClosedState(ticket.Status) ||
            ticket.SlaStage == SlaStage.BreachedL2)
        {
            ticket.NextCheckAt = null;
            return;
        }

        var next = ticket.SlaStage + 1;
        ticket.NextCheckAt = await ThresholdAtAsync(ticket, next, ct);
    }

    /// <summary>
    /// The share of the SLA already used: 0 at the start, 1 at the deadline, more once it is
    /// overdue. Measured on the wall clock between the start of the run and the deadline.
    /// While paused it stays frozen at whatever it was when the clock stopped.
    /// </summary>
    public static double FractionUsed(Ticket ticket, DateTimeOffset now)
    {
        if (ticket.DueAt is not { } due) return 0;

        var start = ticket.SlaStartedAt ?? ticket.CreatedAt;
        var window = (due - start).TotalSeconds;
        if (window <= 0) return now >= due ? 1 : 0;

        var effectiveNow = ticket.PausedAt ?? now;
        return Math.Max(0, (effectiveNow - start).TotalSeconds / window);
    }
}
