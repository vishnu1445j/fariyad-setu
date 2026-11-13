using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Tests;

/// <summary>
/// The SLA clock (CLAUDE.md section 4): it starts, it pauses while we wait for the citizen,
/// it resumes without having cost the office anything, and a reopened ticket gets a fresh run.
/// </summary>
public class SlaClockTests
{
    // Monday 2026-03-02, 09:00 UTC (14:30 in India). Thursday the 5th is a holiday in TestWorld.
    private static readonly DateTimeOffset MondayMorning = new(2026, 3, 2, 9, 0, 0, TimeSpan.Zero);

    private static TicketActionRequest Action(string action, string? remark = null, string? question = null) =>
        new(action, null, null, question, remark);

    [Fact]
    public async Task Starting_the_clock_sets_the_window_and_schedules_the_first_check()
    {
        using var world = new TestWorld(MondayMorning);

        var ticket = await world.FileWaterComplaintAsync();

        Assert.Equal(MondayMorning, ticket.SlaStartedAt);
        Assert.Equal(new DateOnly(2026, 3, 4), IndiaTime.DateOf(ticket.DueAt!.Value));
        Assert.Equal(SlaStage.None, ticket.SlaStage);
        Assert.Equal(0, ticket.EscalationLevel);

        // The escalation job should first look when half the window has gone.
        var halfway = ticket.SlaStartedAt!.Value + (ticket.DueAt.Value - ticket.SlaStartedAt.Value) * 0.5;
        Assert.Equal(halfway, ticket.NextCheckAt);
    }

    [Fact]
    public async Task The_share_of_the_SLA_used_grows_with_time()
    {
        using var world = new TestWorld(MondayMorning);
        var ticket = await world.FileWaterComplaintAsync();
        var window = ticket.DueAt!.Value - ticket.SlaStartedAt!.Value;

        Assert.Equal(0.0, SlaClock.FractionUsed(ticket, MondayMorning), 3);
        Assert.Equal(0.5, SlaClock.FractionUsed(ticket, MondayMorning + window * 0.5), 3);
        Assert.Equal(1.0, SlaClock.FractionUsed(ticket, ticket.DueAt.Value), 3);
        Assert.True(SlaClock.FractionUsed(ticket, ticket.DueAt.Value.AddDays(1)) > 1.0);
    }

    [Fact]
    public async Task Asking_the_citizen_for_information_stops_the_clock()
    {
        using var world = new TestWorld(MondayMorning);
        var service = world.Tickets();
        var ticket = await world.FileWaterComplaintAsync();
        await service.ApplyActionAsync(ticket.Id, world.Talati, Action("start"));

        world.Clock.Advance(TimeSpan.FromHours(5));
        await service.ApplyActionAsync(ticket.Id, world.Talati, Action("ask_info", question: "કઈ શેરીમાં?"));

        Assert.Equal(TicketStatus.WaitingForCitizen, ticket.Status);
        Assert.Equal(world.Clock.GetUtcNow(), ticket.PausedAt);
        Assert.Null(ticket.NextCheckAt);                 // nothing can come due while we wait

        var events = await world.Db.TicketEvents.Where(e => e.TicketId == ticket.Id).Select(e => e.Type).ToListAsync();
        Assert.Contains(TicketEventType.ClockPaused, events);
    }

    [Fact]
    public async Task While_paused_the_share_used_is_frozen_however_long_the_citizen_takes()
    {
        using var world = new TestWorld(MondayMorning);
        var service = world.Tickets();
        var ticket = await world.FileWaterComplaintAsync();
        await service.ApplyActionAsync(ticket.Id, world.Talati, Action("start"));

        world.Clock.Advance(TimeSpan.FromHours(5));
        await service.ApplyActionAsync(ticket.Id, world.Talati, Action("ask_info", question: "કઈ શેરીમાં?"));
        var atPause = SlaClock.FractionUsed(ticket, world.Clock.GetUtcNow());

        world.Clock.Advance(TimeSpan.FromDays(10));      // far beyond the original deadline

        Assert.Equal(atPause, SlaClock.FractionUsed(ticket, world.Clock.GetUtcNow()), 6);
        Assert.Equal("paused", TicketMapper.DueState(ticket, world.Clock.GetUtcNow()));
    }

    [Fact]
    public async Task When_the_citizen_replies_the_deadline_moves_out_by_the_time_we_waited()
    {
        using var world = new TestWorld(MondayMorning);
        var service = world.Tickets();
        var ticket = await world.FileWaterComplaintAsync();
        await service.ApplyActionAsync(ticket.Id, world.Talati, Action("start"));

        world.Clock.Advance(TimeSpan.FromHours(5));
        await service.ApplyActionAsync(ticket.Id, world.Talati, Action("ask_info", question: "કઈ શેરીમાં?"));
        var usedAtPause = SlaClock.FractionUsed(ticket, world.Clock.GetUtcNow());
        var dueBefore = ticket.DueAt!.Value;

        // The citizen takes exactly one day to answer: Monday -> Tuesday.
        world.Clock.Advance(TimeSpan.FromDays(1));
        await service.ApplyActionAsync(ticket.Id, world.Talati, Action("citizen_replied"));

        Assert.Equal(TicketStatus.InProgress, ticket.Status);
        Assert.Null(ticket.PausedAt);
        Assert.Equal(86400, ticket.PausedSeconds);

        // Wednesday's deadline becomes Thursday's - but Thursday is a holiday, so it rolls to Friday.
        Assert.Equal(new DateOnly(2026, 3, 4), IndiaTime.DateOf(dueBefore));
        Assert.Equal(new DateOnly(2026, 3, 6), IndiaTime.DateOf(ticket.DueAt.Value));

        // The office is no worse off than at the moment it asked.
        Assert.True(SlaClock.FractionUsed(ticket, world.Clock.GetUtcNow()) <= usedAtPause + 1e-9);
        Assert.NotNull(ticket.NextCheckAt);              // the escalation job is watching again
    }

    [Fact]
    public async Task A_reply_that_lands_the_deadline_on_a_weekend_rolls_it_to_Monday()
    {
        using var world = new TestWorld(MondayMorning);
        var service = world.Tickets();
        var ticket = await world.FileWaterComplaintAsync();          // due Wednesday the 4th
        await service.ApplyActionAsync(ticket.Id, world.Talati, Action("start"));
        await service.ApplyActionAsync(ticket.Id, world.Talati, Action("ask_info", question: "?"));

        world.Clock.Advance(TimeSpan.FromDays(3));                   // Wednesday + 3 days = Saturday
        await service.ApplyActionAsync(ticket.Id, world.Talati, Action("citizen_replied"));

        var due = IndiaTime.ToIst(ticket.DueAt!.Value);
        Assert.Equal(DayOfWeek.Monday, due.DayOfWeek);
        Assert.Equal(new DateOnly(2026, 3, 9), IndiaTime.DateOf(ticket.DueAt.Value));
    }

    [Fact]
    public async Task Pausing_twice_or_resuming_when_not_paused_changes_nothing()
    {
        using var world = new TestWorld(MondayMorning);
        var ticket = await world.FileWaterComplaintAsync();
        var clock = world.Sla();
        var due = ticket.DueAt;

        await clock.ResumeAsync(ticket, MondayMorning.AddHours(3));       // was never paused
        Assert.Equal(due, ticket.DueAt);
        Assert.Equal(0, ticket.PausedSeconds);

        clock.Pause(ticket, MondayMorning.AddHours(1));
        clock.Pause(ticket, MondayMorning.AddHours(2));                   // second pause ignored
        Assert.Equal(MondayMorning.AddHours(1), ticket.PausedAt);
    }

    [Fact]
    public async Task The_four_rungs_come_due_at_50_percent_80_percent_the_deadline_and_3_working_days_after()
    {
        using var world = new TestWorld(MondayMorning);
        var ticket = await world.FileWaterComplaintAsync();
        var clock = world.Sla();
        var start = ticket.SlaStartedAt!.Value;
        var window = ticket.DueAt!.Value - start;

        Assert.Equal(start + window * 0.5, await clock.ThresholdAtAsync(ticket, SlaStage.Reminder50));
        Assert.Equal(start + window * 0.8, await clock.ThresholdAtAsync(ticket, SlaStage.Warning80));
        Assert.Equal(ticket.DueAt, await clock.ThresholdAtAsync(ticket, SlaStage.BreachedL1));

        // Due Wednesday the 4th. Three working days on: Thursday is a holiday, so Friday,
        // Monday, Tuesday the 10th.
        var l2 = await clock.ThresholdAtAsync(ticket, SlaStage.BreachedL2);
        Assert.Equal(new DateOnly(2026, 3, 10), IndiaTime.DateOf(l2!.Value));
        Assert.Null(await clock.ThresholdAtAsync(ticket, SlaStage.None));
    }

    [Fact]
    public async Task Resolving_a_ticket_stops_the_escalation_job_looking_at_it()
    {
        using var world = new TestWorld(MondayMorning);
        var service = world.Tickets();
        var ticket = await world.FileWaterComplaintAsync();
        await service.ApplyActionAsync(ticket.Id, world.Talati, Action("start"));
        Assert.NotNull(ticket.NextCheckAt);

        await service.ApplyActionAsync(ticket.Id, world.Talati, Action("resolve", remark: "મોટર બદલી"));

        Assert.Null(ticket.NextCheckAt);
        Assert.Equal("done", TicketMapper.DueState(ticket, world.Clock.GetUtcNow()));
    }

    [Fact]
    public async Task A_reopened_ticket_gets_a_fresh_run_with_the_same_number_of_days()
    {
        using var world = new TestWorld(MondayMorning);
        var service = world.Tickets();
        var ticket = await world.FileWaterComplaintAsync();
        await service.ApplyActionAsync(ticket.Id, world.Talati, Action("start"));
        await service.ApplyActionAsync(ticket.Id, world.Talati, Action("resolve", remark: "થઈ ગયું"));

        // The citizen says no on Friday the 6th.
        world.Clock.Set(new DateTimeOffset(2026, 3, 6, 9, 0, 0, TimeSpan.Zero));
        await service.AddFeedbackAsync(ticket.Id, isSatisfied: false, rating: null, comment: null);

        Assert.Equal(1, ticket.ReopenCount);
        Assert.Equal(2, ticket.SlaDays);                                          // same SLA
        Assert.Equal(world.Clock.GetUtcNow(), ticket.SlaStartedAt);               // fresh run
        Assert.Equal(new DateOnly(2026, 3, 10), IndiaTime.DateOf(ticket.DueAt!.Value));   // Fri + Mon, Tue
        Assert.Equal(SlaStage.None, ticket.SlaStage);                             // ladder starts again
        Assert.NotNull(ticket.NextCheckAt);
    }

    [Theory]
    [InlineData(0.10, "green")]
    [InlineData(0.79, "green")]
    [InlineData(0.81, "amber")]
    [InlineData(0.99, "amber")]
    [InlineData(1.01, "red")]
    public async Task The_queue_colour_follows_the_clock(double fraction, string expected)
    {
        using var world = new TestWorld(MondayMorning);
        var ticket = await world.FileWaterComplaintAsync();
        var window = ticket.DueAt!.Value - ticket.SlaStartedAt!.Value;

        var at = ticket.SlaStartedAt.Value + window * fraction;

        Assert.Equal(expected, TicketMapper.DueState(ticket, at));
    }
}
