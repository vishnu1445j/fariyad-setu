using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Tests;

/// <summary>
/// /demo/fast-forward is step 5 of the jury demo (CLAUDE.md section 12): the ticket turns
/// amber, then red, and the TDO gets the escalation. These tests are that sequence - and
/// they check it is the real escalation code firing, not a shortcut.
/// </summary>
public class DemoServiceTests
{
    // A Wednesday, so "3 working days ago" has ordinary weekdays to land on.
    private static readonly DateTimeOffset Now = new(2026, 3, 18, 6, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task The_demo_sequence_green_amber_red_then_L2()
    {
        using var world = new TestWorld(Now);
        var ticket = await world.FileWaterComplaintAsync();
        var demo = world.Demo();
        Assert.Equal("green", TicketMapper.DueState(ticket, Now));

        // 50%: the officer is reminded. Still green.
        var r50 = await demo.FastForwardAsync(ticket.Id, percent: 50, workingDaysPastDeadline: 0);
        Assert.Equal(new[] { SlaStage.Reminder50 }, r50.Steps.Select(s => s.Stage));
        Assert.Equal("green", TicketMapper.DueState(ticket, Now));

        // 80%: warning. Amber.
        var r80 = await demo.FastForwardAsync(ticket.Id, percent: 80, workingDaysPastDeadline: 0);
        Assert.Equal(new[] { SlaStage.Warning80 }, r80.Steps.Select(s => s.Stage));
        Assert.Equal("amber", TicketMapper.DueState(ticket, Now));
        Assert.Equal(0, ticket.EscalationLevel);

        // 100%: breached. Red, and the TDO is told.
        var r100 = await demo.FastForwardAsync(ticket.Id, percent: 100, workingDaysPastDeadline: 0);
        var l1 = Assert.Single(r100.Steps);
        Assert.Equal(SlaStage.BreachedL1, l1.Stage);
        Assert.Equal(new[] { world.Tdo.Id }, l1.NotifiedOfficerIds);
        Assert.Equal("red", TicketMapper.DueState(ticket, Now));
        Assert.Equal(1, ticket.EscalationLevel);

        // Breach + 3 working days: L2, and the DDO is told.
        var rL2 = await demo.FastForwardAsync(ticket.Id, percent: 100, workingDaysPastDeadline: 3);
        var l2 = Assert.Single(rL2.Steps);
        Assert.Equal(SlaStage.BreachedL2, l2.Stage);
        Assert.Equal(new[] { world.Ddo.Id }, l2.NotifiedOfficerIds);
        Assert.Equal(2, ticket.EscalationLevel);

        // Every rung left a ticket_event row, in ladder order.
        var ladder = await world.Db.TicketEvents
            .Where(e => e.TicketId == ticket.Id &&
                        (e.Type == TicketEventType.SlaReminder ||
                         e.Type == TicketEventType.SlaWarning ||
                         e.Type == TicketEventType.Escalated))
            .OrderBy(e => e.CreatedAt)
            .Select(e => e.Type)
            .ToListAsync();

        Assert.Equal(
            new[] { TicketEventType.SlaReminder, TicketEventType.SlaWarning, TicketEventType.Escalated, TicketEventType.Escalated },
            ladder);
    }

    [Fact]
    public async Task Fast_forward_moves_the_window_not_just_a_flag()
    {
        using var world = new TestWorld(Now);
        var ticket = await world.FileWaterComplaintAsync();
        var window = ticket.DueAt!.Value - ticket.SlaStartedAt!.Value;

        await world.Demo().FastForwardAsync(ticket.Id, percent: 80, workingDaysPastDeadline: 0);

        // The ticket now genuinely looks 80% old to anything that reads the clock.
        Assert.InRange(SlaClock.FractionUsed(ticket, Now), 0.80, 0.81);
        // Same length of SLA - it was slid into the past, not shortened.
        Assert.Equal(window, ticket.DueAt.Value - ticket.SlaStartedAt.Value);
        // And it cannot have started its SLA before it was created.
        Assert.True(ticket.CreatedAt <= ticket.SlaStartedAt);
    }

    [Fact]
    public async Task Fast_forward_never_moves_a_ticket_backwards()
    {
        using var world = new TestWorld(Now);
        var ticket = await world.FileWaterComplaintAsync();
        var demo = world.Demo();

        await demo.FastForwardAsync(ticket.Id, percent: 80, workingDaysPastDeadline: 0);
        var dueAfter80 = ticket.DueAt;

        var again = await demo.FastForwardAsync(ticket.Id, percent: 50, workingDaysPastDeadline: 0);

        Assert.Empty(again.Steps);
        Assert.Equal(dueAfter80, ticket.DueAt);
        Assert.Equal(SlaStage.Warning80, ticket.SlaStage);
    }

    [Fact]
    public async Task Jumping_straight_to_L2_records_the_whole_ladder_on_the_way()
    {
        using var world = new TestWorld(Now);
        var ticket = await world.FileWaterComplaintAsync();

        var result = await world.Demo().FastForwardAsync(ticket.Id, percent: 100, workingDaysPastDeadline: 3);

        Assert.Equal(
            new[] { SlaStage.Reminder50, SlaStage.Warning80, SlaStage.BreachedL1, SlaStage.BreachedL2 },
            result.Steps.Select(s => s.Stage));
        Assert.Equal(2, ticket.EscalationLevel);
        Assert.Equal(new[] { world.Ddo.Id }, result.Steps[^1].NotifiedOfficerIds);
    }

    [Fact]
    public async Task The_audit_trail_says_plainly_that_the_clock_was_moved_for_a_demo()
    {
        using var world = new TestWorld(Now);
        var ticket = await world.FileWaterComplaintAsync();

        await world.Demo().FastForwardAsync(ticket.Id, percent: 50, workingDaysPastDeadline: 0);

        var marker = await world.Db.TicketEvents
            .Where(e => e.TicketId == ticket.Id && e.Type == TicketEventType.RemarkAdded)
            .SingleAsync();
        Assert.Contains("ડેમો", marker.Note);
        Assert.Contains("\"demo\":true", marker.DataJson);
    }

    [Fact]
    public async Task A_ticket_still_in_triage_has_no_clock_to_move()
    {
        using var world = new TestWorld(Now);
        var ticket = await world.Tickets().CreateAsync(new CreateTicketRequest(
            "કંઈક તકલીફ છે", "9876543210", null, world.Village.Code, null,
            SubCategoryCode: null, TicketChannel.Paper, null));
        Assert.Equal(TicketStatus.Triage, ticket.Status);

        await Assert.ThrowsAsync<ValidationFailedException>(
            () => world.Demo().FastForwardAsync(ticket.Id, 50, 0));
    }

    [Fact]
    public async Task A_paused_ticket_cannot_be_fast_forwarded()
    {
        using var world = new TestWorld(Now);
        var service = world.Tickets();
        var ticket = await world.FileWaterComplaintAsync();
        await service.ApplyActionAsync(ticket.Id, world.Talati, new TicketActionRequest("start", null, null, null, null));
        await service.ApplyActionAsync(ticket.Id, world.Talati, new TicketActionRequest("ask_info", null, null, "?", null));

        await Assert.ThrowsAsync<ValidationFailedException>(
            () => world.Demo().FastForwardAsync(ticket.Id, 80, 0));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(101, 0)]
    [InlineData(50, -1)]
    public async Task Nonsense_values_are_refused(int percent, int daysPast)
    {
        using var world = new TestWorld(Now);
        var ticket = await world.FileWaterComplaintAsync();

        await Assert.ThrowsAsync<ValidationFailedException>(
            () => world.Demo().FastForwardAsync(ticket.Id, percent, daysPast));
    }
}
