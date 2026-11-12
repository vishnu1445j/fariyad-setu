using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Services;

namespace FariyadSetu.Tests;

/// <summary>
/// The status machine is the one place a ticket is allowed to change state, so these tests
/// pin down the exact table from CLAUDE.md section 4 - including what must NOT be possible.
/// </summary>
public class StatusMachineTests
{
    [Theory]
    [InlineData(TicketStatus.New, TicketStatus.Triage)]
    [InlineData(TicketStatus.New, TicketStatus.Assigned)]
    [InlineData(TicketStatus.Triage, TicketStatus.Assigned)]
    [InlineData(TicketStatus.Assigned, TicketStatus.InProgress)]
    [InlineData(TicketStatus.Assigned, TicketStatus.Forwarded)]
    [InlineData(TicketStatus.InProgress, TicketStatus.WaitingForCitizen)]
    [InlineData(TicketStatus.WaitingForCitizen, TicketStatus.InProgress)]
    [InlineData(TicketStatus.InProgress, TicketStatus.Resolved)]
    [InlineData(TicketStatus.Forwarded, TicketStatus.Resolved)]
    [InlineData(TicketStatus.Resolved, TicketStatus.Closed)]
    [InlineData(TicketStatus.Resolved, TicketStatus.Reopened)]
    [InlineData(TicketStatus.Closed, TicketStatus.Reopened)]
    [InlineData(TicketStatus.Reopened, TicketStatus.Assigned)]
    public void Allows_the_transitions_in_the_spec(TicketStatus from, TicketStatus to)
    {
        Assert.True(StatusMachine.CanTransition(from, to));
    }

    [Theory]
    // Work cannot start before the ticket has been given to someone.
    [InlineData(TicketStatus.New, TicketStatus.InProgress)]
    [InlineData(TicketStatus.New, TicketStatus.Resolved)]
    [InlineData(TicketStatus.Triage, TicketStatus.InProgress)]
    // You cannot resolve a ticket nobody has started.
    [InlineData(TicketStatus.Assigned, TicketStatus.Resolved)]
    [InlineData(TicketStatus.Assigned, TicketStatus.Closed)]
    // Closing must go through Resolved, so there is always a closing remark.
    [InlineData(TicketStatus.InProgress, TicketStatus.Closed)]
    // A reopened ticket is re-assigned first; it never jumps back into work or straight to done.
    [InlineData(TicketStatus.Reopened, TicketStatus.InProgress)]
    [InlineData(TicketStatus.Reopened, TicketStatus.Resolved)]
    // Waiting for the citizen is not a state you can resolve from.
    [InlineData(TicketStatus.WaitingForCitizen, TicketStatus.Resolved)]
    // No going backwards.
    [InlineData(TicketStatus.Assigned, TicketStatus.New)]
    [InlineData(TicketStatus.Resolved, TicketStatus.InProgress)]
    [InlineData(TicketStatus.Closed, TicketStatus.Closed)]
    public void Refuses_everything_else(TicketStatus from, TicketStatus to)
    {
        Assert.False(StatusMachine.CanTransition(from, to));
    }

    [Fact]
    public void EnsureCanTransition_throws_with_a_message_naming_the_legal_moves()
    {
        var ex = Assert.Throws<InvalidStatusTransitionException>(
            () => StatusMachine.EnsureCanTransition(TicketStatus.New, TicketStatus.Resolved));

        Assert.Equal(TicketStatus.New, ex.From);
        Assert.Equal(TicketStatus.Resolved, ex.To);
        Assert.Contains("Triage", ex.Message);
        Assert.Contains("Assigned", ex.Message);
    }

    [Fact]
    public void A_ticket_can_always_be_reopened_from_a_finished_state()
    {
        Assert.Contains(TicketStatus.Reopened, StatusMachine.NextStatuses(TicketStatus.Resolved));
        Assert.Contains(TicketStatus.Reopened, StatusMachine.NextStatuses(TicketStatus.Closed));
    }

    [Fact]
    public void Knows_which_states_stop_the_clock()
    {
        Assert.True(StatusMachine.IsClosedState(TicketStatus.Resolved));
        Assert.True(StatusMachine.IsClosedState(TicketStatus.Closed));
        Assert.False(StatusMachine.IsClosedState(TicketStatus.Forwarded));   // still ours to chase

        Assert.True(StatusMachine.IsClockPaused(TicketStatus.WaitingForCitizen));
        Assert.False(StatusMachine.IsClockPaused(TicketStatus.InProgress));
    }

    [Fact]
    public void Every_status_except_the_final_ones_leads_somewhere()
    {
        foreach (var status in Enum.GetValues<TicketStatus>())
        {
            var next = StatusMachine.NextStatuses(status);
            if (status is TicketStatus.Closed or TicketStatus.Resolved)
            {
                Assert.NotEmpty(next);   // both can still be reopened
                continue;
            }
            Assert.True(next.Count > 0, $"{status} is a dead end - a ticket could get stuck there.");
        }
    }
}
