using FariyadSetu.Api.Domain;

namespace FariyadSetu.Api.Services;

/// <summary>
/// The ticket status machine from CLAUDE.md section 4, as an explicit transition table.
///
///   New → Triage (only when AI confidence &lt; 0.75) → Assigned → InProgress ⇄ WaitingForCitizen
///   → Resolved → Closed,  Resolved/Closed → Reopened → Assigned,  Assigned → Forwarded.
///
/// Anything not in this table is refused, and the API answers 409. Keeping it as data rather
/// than scattered if-statements is the point: one place to read, one place to change.
/// </summary>
public static class StatusMachine
{
    private static readonly Dictionary<TicketStatus, TicketStatus[]> Allowed = new()
    {
        [TicketStatus.New] = new[] { TicketStatus.Triage, TicketStatus.Assigned },
        [TicketStatus.Triage] = new[] { TicketStatus.Assigned },

        // Forwarded is for subjects owned by another organisation; we keep tracking the clock.
        [TicketStatus.Assigned] = new[] { TicketStatus.InProgress, TicketStatus.Forwarded },

        [TicketStatus.InProgress] = new[] { TicketStatus.WaitingForCitizen, TicketStatus.Resolved },
        [TicketStatus.WaitingForCitizen] = new[] { TicketStatus.InProgress },

        // An external body reports back and the officer records the outcome.
        [TicketStatus.Forwarded] = new[] { TicketStatus.Resolved },

        [TicketStatus.Resolved] = new[] { TicketStatus.Closed, TicketStatus.Reopened },
        [TicketStatus.Closed] = new[] { TicketStatus.Reopened },

        // A reopened ticket goes back to an officer, never straight to work.
        [TicketStatus.Reopened] = new[] { TicketStatus.Assigned }
    };

    public static bool CanTransition(TicketStatus from, TicketStatus to) =>
        Allowed.TryGetValue(from, out var targets) && targets.Contains(to);

    public static IReadOnlyList<TicketStatus> NextStatuses(TicketStatus from) =>
        Allowed.TryGetValue(from, out var targets) ? targets : Array.Empty<TicketStatus>();

    /// <summary>Throws <see cref="InvalidStatusTransitionException"/>, which the API turns into a 409.</summary>
    public static void EnsureCanTransition(TicketStatus from, TicketStatus to)
    {
        if (!CanTransition(from, to))
        {
            throw new InvalidStatusTransitionException(from, to);
        }
    }

    /// <summary>True once the work is done - used by the SLA clock and the dashboard.</summary>
    public static bool IsClosedState(TicketStatus status) =>
        status is TicketStatus.Resolved or TicketStatus.Closed;

    /// <summary>The SLA clock pauses here, because the delay is not the office's fault.</summary>
    public static bool IsClockPaused(TicketStatus status) =>
        status is TicketStatus.WaitingForCitizen;
}

public class InvalidStatusTransitionException : Exception
{
    public TicketStatus From { get; }
    public TicketStatus To { get; }

    public InvalidStatusTransitionException(TicketStatus from, TicketStatus to)
        : base($"Cannot move a ticket from {from} to {to}. Allowed from {from}: " +
               (StatusMachine.NextStatuses(from).Count == 0
                   ? "nothing - it is a final state"
                   : string.Join(", ", StatusMachine.NextStatuses(from))))
    {
        From = from;
        To = to;
    }
}
