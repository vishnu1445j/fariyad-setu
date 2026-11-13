using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Jobs;
using FariyadSetu.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace FariyadSetu.Tests;

/// <summary>
/// The escalation ladder, rung by rung (CLAUDE.md section 4):
///
///   50% used          reminder            -> assigned officer
///   80% used          warning (amber)     -> officer + branch head
///   deadline passed   escalation L1 (red) -> TDO
///   + 3 working days  escalation L2       -> DDO
/// </summary>
public class EscalationServiceTests
{
    private static readonly DateTimeOffset MondayMorning = new(2026, 3, 2, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Moves the test clock to one second past the moment a rung comes due.</summary>
    private static async Task GoJustPastAsync(TestWorld world, Ticket ticket, SlaStage rung)
    {
        var at = await world.Sla().ThresholdAtAsync(ticket, rung);
        world.Clock.Set(at!.Value.AddSeconds(1));
    }

    private static async Task<List<TicketEvent>> EventsAsync(TestWorld world, Ticket ticket, TicketEventType type) =>
        await world.Db.TicketEvents
            .Where(e => e.TicketId == ticket.Id && e.Type == type)
            .OrderBy(e => e.CreatedAt)
            .ToListAsync();

    // ---------------------------------------------------------------- each rung

    [Fact]
    public async Task Nothing_fires_before_half_the_time_has_gone()
    {
        using var world = new TestWorld(MondayMorning);
        var ticket = await world.FileWaterComplaintAsync();

        world.Clock.Advance(TimeSpan.FromHours(6));     // well under 50% of a 57-hour window
        var steps = await world.Escalation().CheckTicketAsync(ticket.Id);

        Assert.Empty(steps);
        Assert.Equal(SlaStage.None, ticket.SlaStage);
        Assert.Equal(0, ticket.EscalationLevel);
    }

    [Fact]
    public async Task At_50_percent_the_assigned_officer_is_reminded()
    {
        using var world = new TestWorld(MondayMorning);
        var ticket = await world.FileWaterComplaintAsync();
        var bus = world.Bus.Subscribe("test");

        await GoJustPastAsync(world, ticket, SlaStage.Reminder50);
        var steps = await world.Escalation().CheckTicketAsync(ticket.Id);

        var step = Assert.Single(steps);
        Assert.Equal(SlaStage.Reminder50, step.Stage);
        Assert.Equal(new[] { world.Talati.Id }, step.NotifiedOfficerIds);

        Assert.Equal(SlaStage.Reminder50, ticket.SlaStage);
        Assert.Equal(0, ticket.EscalationLevel);                         // a reminder is not an escalation
        Assert.Equal("green", TicketMapper.DueState(ticket, world.Clock.GetUtcNow()));
        Assert.Single(await EventsAsync(world, ticket, TicketEventType.SlaReminder));

        var published = Assert.Single(TestWorld.Drain(bus));
        Assert.Equal("sla_reminder", published.Kind);
        Assert.Equal("officer_reminder_50", published.TemplateKey);
        Assert.False(published.NotifyCitizen);                           // internal nudge only
    }

    [Fact]
    public async Task At_80_percent_the_officer_and_the_branch_head_are_warned_and_the_ticket_is_amber()
    {
        using var world = new TestWorld(MondayMorning);
        var ticket = await world.FileWaterComplaintAsync();
        await GoJustPastAsync(world, ticket, SlaStage.Reminder50);
        await world.Escalation().CheckTicketAsync(ticket.Id);

        await GoJustPastAsync(world, ticket, SlaStage.Warning80);
        var steps = await world.Escalation().CheckTicketAsync(ticket.Id);

        var step = Assert.Single(steps);
        Assert.Equal(SlaStage.Warning80, step.Stage);
        // The Talati did the work; the taluka water officer is the head of that branch.
        Assert.Equal(
            new[] { world.Talati.Id, world.WaterOfficer.Id }.OrderBy(x => x),
            step.NotifiedOfficerIds.OrderBy(x => x));

        Assert.Equal("amber", TicketMapper.DueState(ticket, world.Clock.GetUtcNow()));
        Assert.Equal(0, ticket.EscalationLevel);
        Assert.Single(await EventsAsync(world, ticket, TicketEventType.SlaWarning));
    }

    [Fact]
    public async Task When_the_deadline_passes_it_is_escalation_L1_to_the_TDO_and_the_ticket_is_red()
    {
        using var world = new TestWorld(MondayMorning);
        var ticket = await world.FileWaterComplaintAsync();
        var escalation = world.Escalation();
        await GoJustPastAsync(world, ticket, SlaStage.Reminder50); await escalation.CheckTicketAsync(ticket.Id);
        await GoJustPastAsync(world, ticket, SlaStage.Warning80); await escalation.CheckTicketAsync(ticket.Id);
        var bus = world.Bus.Subscribe("test");

        await GoJustPastAsync(world, ticket, SlaStage.BreachedL1);
        var steps = await escalation.CheckTicketAsync(ticket.Id);

        var step = Assert.Single(steps);
        Assert.Equal(SlaStage.BreachedL1, step.Stage);
        Assert.Equal(new[] { world.Tdo.Id }, step.NotifiedOfficerIds);

        Assert.Equal(1, ticket.EscalationLevel);
        Assert.Equal("red", TicketMapper.DueState(ticket, world.Clock.GetUtcNow()));
        Assert.Single(await EventsAsync(world, ticket, TicketEventType.Escalated));

        var published = Assert.Single(TestWorld.Drain(bus));
        Assert.Equal("escalation_l1", published.Kind);
        Assert.True(published.NotifyCitizen);            // the citizen is told the deadline was missed
    }

    [Fact]
    public async Task Three_working_days_after_the_deadline_it_is_escalation_L2_to_the_DDO()
    {
        using var world = new TestWorld(MondayMorning);
        var ticket = await world.FileWaterComplaintAsync();
        var escalation = world.Escalation();
        foreach (var rung in new[] { SlaStage.Reminder50, SlaStage.Warning80, SlaStage.BreachedL1 })
        {
            await GoJustPastAsync(world, ticket, rung);
            await escalation.CheckTicketAsync(ticket.Id);
        }

        await GoJustPastAsync(world, ticket, SlaStage.BreachedL2);
        var steps = await escalation.CheckTicketAsync(ticket.Id);

        var step = Assert.Single(steps);
        Assert.Equal(SlaStage.BreachedL2, step.Stage);
        Assert.Equal(new[] { world.Ddo.Id }, step.NotifiedOfficerIds);

        Assert.Equal(2, ticket.EscalationLevel);
        Assert.Equal(2, (await EventsAsync(world, ticket, TicketEventType.Escalated)).Count);   // L1 and L2
        Assert.Null(ticket.NextCheckAt);                 // top of the ladder - nothing left to schedule
    }

    [Fact]
    public async Task L2_does_not_fire_two_working_days_after_the_deadline()
    {
        using var world = new TestWorld(MondayMorning);
        var ticket = await world.FileWaterComplaintAsync();     // due Wednesday the 4th
        var escalation = world.Escalation();

        // Monday the 9th, midday: Friday and Monday have passed - that is only two working
        // days, because Thursday the 5th was a holiday.
        world.Clock.Set(new DateTimeOffset(2026, 3, 9, 7, 0, 0, TimeSpan.Zero));
        await escalation.CheckTicketAsync(ticket.Id);

        Assert.Equal(SlaStage.BreachedL1, ticket.SlaStage);
        Assert.Equal(1, ticket.EscalationLevel);
    }

    // ---------------------------------------------------------------- behaviour around the rungs

    [Fact]
    public async Task Every_rung_fires_exactly_once()
    {
        using var world = new TestWorld(MondayMorning);
        var ticket = await world.FileWaterComplaintAsync();
        var escalation = world.Escalation();

        await GoJustPastAsync(world, ticket, SlaStage.Reminder50);
        Assert.Single(await escalation.CheckTicketAsync(ticket.Id));

        // The job runs again 15 minutes later, and again: no second reminder.
        world.Clock.Advance(TimeSpan.FromMinutes(15));
        Assert.Empty(await escalation.CheckTicketAsync(ticket.Id));
        world.Clock.Advance(TimeSpan.FromMinutes(15));
        Assert.Empty(await escalation.CheckTicketAsync(ticket.Id));

        Assert.Single(await EventsAsync(world, ticket, TicketEventType.SlaReminder));
    }

    [Fact]
    public async Task After_each_rung_the_next_check_is_scheduled_for_the_next_rung()
    {
        using var world = new TestWorld(MondayMorning);
        var ticket = await world.FileWaterComplaintAsync();
        var escalation = world.Escalation();
        var clock = world.Sla();

        Assert.Equal(await clock.ThresholdAtAsync(ticket, SlaStage.Reminder50), ticket.NextCheckAt);

        await GoJustPastAsync(world, ticket, SlaStage.Reminder50);
        await escalation.CheckTicketAsync(ticket.Id);
        Assert.Equal(await clock.ThresholdAtAsync(ticket, SlaStage.Warning80), ticket.NextCheckAt);

        await GoJustPastAsync(world, ticket, SlaStage.Warning80);
        await escalation.CheckTicketAsync(ticket.Id);
        Assert.Equal(ticket.DueAt, ticket.NextCheckAt);

        await GoJustPastAsync(world, ticket, SlaStage.BreachedL1);
        await escalation.CheckTicketAsync(ticket.Id);
        Assert.Equal(await clock.ThresholdAtAsync(ticket, SlaStage.BreachedL2), ticket.NextCheckAt);
    }

    [Fact]
    public async Task If_the_checker_was_down_every_missed_rung_is_recorded_but_only_the_highest_notifies()
    {
        using var world = new TestWorld(MondayMorning);
        var ticket = await world.FileWaterComplaintAsync();
        var bus = world.Bus.Subscribe("test");

        // Nobody looked until after the deadline.
        await GoJustPastAsync(world, ticket, SlaStage.BreachedL1);
        var steps = await world.Escalation().CheckTicketAsync(ticket.Id);

        Assert.Equal(
            new[] { SlaStage.Reminder50, SlaStage.Warning80, SlaStage.BreachedL1 },
            steps.Select(s => s.Stage));

        // The audit trail is complete...
        Assert.Single(await EventsAsync(world, ticket, TicketEventType.SlaReminder));
        Assert.Single(await EventsAsync(world, ticket, TicketEventType.SlaWarning));
        Assert.Single(await EventsAsync(world, ticket, TicketEventType.Escalated));

        // ...but nobody gets a "half your time is gone" reminder about an overdue ticket.
        Assert.True(steps[0].CaughtUp);
        Assert.True(steps[1].CaughtUp);
        Assert.False(steps[2].CaughtUp);
        Assert.Empty(steps[0].NotifiedOfficerIds);
        Assert.Empty(steps[1].NotifiedOfficerIds);
        Assert.Equal(new[] { world.Tdo.Id }, steps[2].NotifiedOfficerIds);

        var published = Assert.Single(TestWorld.Drain(bus));
        Assert.Equal("escalation_l1", published.Kind);
    }

    [Fact]
    public async Task A_ticket_waiting_for_the_citizen_does_not_escalate_however_late_it_gets()
    {
        using var world = new TestWorld(MondayMorning);
        var service = world.Tickets();
        var ticket = await world.FileWaterComplaintAsync();
        await service.ApplyActionAsync(ticket.Id, world.Talati, new TicketActionRequest("start", null, null, null, null));
        await service.ApplyActionAsync(ticket.Id, world.Talati, new TicketActionRequest("ask_info", null, null, "કઈ શેરી?", null));

        world.Clock.Advance(TimeSpan.FromDays(20));
        var steps = await world.Escalation().CheckTicketAsync(ticket.Id);

        Assert.Empty(steps);
        Assert.Equal(SlaStage.None, ticket.SlaStage);
        Assert.Equal(0, await world.Escalation().SweepAsync());
    }

    [Fact]
    public async Task A_resolved_ticket_does_not_escalate()
    {
        using var world = new TestWorld(MondayMorning);
        var service = world.Tickets();
        var ticket = await world.FileWaterComplaintAsync();
        await service.ApplyActionAsync(ticket.Id, world.Talati, new TicketActionRequest("start", null, null, null, null));
        await service.ApplyActionAsync(ticket.Id, world.Talati, new TicketActionRequest("resolve", null, null, null, "થઈ ગયું"));

        world.Clock.Advance(TimeSpan.FromDays(20));

        Assert.Empty(await world.Escalation().CheckTicketAsync(ticket.Id));
        Assert.Equal(0, await world.Escalation().SweepAsync());
    }

    [Fact]
    public async Task A_forwarded_ticket_still_escalates_because_it_is_still_ours_to_chase()
    {
        using var world = new TestWorld(MondayMorning);
        var ticket = await world.Tickets().CreateAsync(new CreateTicketRequest(
            "વીજળીનો વાયર તૂટીને રસ્તા પર પડ્યો છે", "9876543210", null,
            world.Village.Code, null, world.FallenWire.Code, TicketChannel.Phone, null));
        Assert.Equal(TicketStatus.Forwarded, ticket.Status);

        await GoJustPastAsync(world, ticket, SlaStage.BreachedL1);
        await world.Escalation().CheckTicketAsync(ticket.Id);

        Assert.Equal(SlaStage.BreachedL1, ticket.SlaStage);
        Assert.Equal(1, ticket.EscalationLevel);
    }

    [Fact]
    public async Task The_sweep_only_touches_tickets_whose_check_has_come_due()
    {
        using var world = new TestWorld(MondayMorning);
        var early = await world.FileWaterComplaintAsync("9876543210");

        // A second complaint a day later has a later window.
        world.Clock.Advance(TimeSpan.FromDays(1));
        var later = await world.FileWaterComplaintAsync("9123456789");

        // Past the first ticket's 50% mark, but not the second's.
        await GoJustPastAsync(world, early, SlaStage.Reminder50);
        var fired = await world.Escalation().SweepAsync();

        Assert.Equal(1, fired);
        Assert.Equal(SlaStage.Reminder50, early.SlaStage);
        Assert.Equal(SlaStage.None, later.SlaStage);
    }

    [Fact]
    public async Task Reopening_an_escalated_ticket_starts_the_ladder_again_from_the_bottom()
    {
        using var world = new TestWorld(MondayMorning);
        var service = world.Tickets();
        var ticket = await world.FileWaterComplaintAsync();
        await service.ApplyActionAsync(ticket.Id, world.Talati, new TicketActionRequest("start", null, null, null, null));

        await GoJustPastAsync(world, ticket, SlaStage.BreachedL1);
        await world.Escalation().CheckTicketAsync(ticket.Id);
        Assert.Equal(1, ticket.EscalationLevel);

        await service.ApplyActionAsync(ticket.Id, world.Talati, new TicketActionRequest("resolve", null, null, null, "મોડું થયું પણ થઈ ગયું"));
        world.Clock.Advance(TimeSpan.FromHours(2));
        await service.AddFeedbackAsync(ticket.Id, isSatisfied: false, rating: null, comment: null);

        Assert.Equal(TicketStatus.Assigned, ticket.Status);
        Assert.Equal(SlaStage.None, ticket.SlaStage);
        Assert.Equal(0, ticket.EscalationLevel);
        Assert.Equal("green", TicketMapper.DueState(ticket, world.Clock.GetUtcNow()));
    }

    [Fact]
    public async Task A_district_level_ticket_escalates_to_the_TDO_of_the_village_it_came_from()
    {
        using var world = new TestWorld(MondayMorning);
        var ticket = await world.Tickets().CreateAsync(new CreateTicketRequest(
            "મારી બાનું ઘડપણ પેન્શન નથી આવ્યું", "9876543210", null,
            world.Village.Code, null, world.PensionOldAge.Code, TicketChannel.Operator, null));
        Assert.Equal(world.District.Id, ticket.AssignedJurisdictionId);   // no taluka above the work itself

        await GoJustPastAsync(world, ticket, SlaStage.BreachedL1);
        var steps = await world.Escalation().CheckTicketAsync(ticket.Id);

        Assert.Equal(new[] { world.Tdo.Id }, steps[^1].NotifiedOfficerIds);
    }

    // ---------------------------------------------------------------- the daily digest

    [Fact]
    public async Task The_daily_digest_counts_pending_overdue_and_due_today_per_officer_and_per_taluka()
    {
        using var world = new TestWorld(MondayMorning);
        await world.FileWaterComplaintAsync("9876543210");             // Talati, due Wednesday
        await world.Tickets().CreateAsync(new CreateTicketRequest(
            "રસ્તો તૂટી ગયો છે", "9123456789", null,
            world.Village.Code, null, world.RoadDamaged.Code, TicketChannel.Operator, null));   // construction, 15 days

        // Wednesday the 4th, 09:00 in India: the water ticket falls due today.
        world.Clock.Set(new DateTimeOffset(2026, 3, 4, 3, 30, 0, TimeSpan.Zero));
        var job = new PendencyDigestJob(world.Db, world.Clock, NullLogger<PendencyDigestJob>.Instance);
        var lines = await job.BuildAsync();

        var talati = Assert.Single(lines, l => l.OfficerCode == world.Talati.Code);
        Assert.Equal((1, 0, 1), (talati.Pending, talati.Breached, talati.DueToday));

        // The TDO's line covers the whole taluka: both tickets.
        var tdo = Assert.Single(lines, l => l.OfficerCode == world.Tdo.Code);
        Assert.Equal(2, tdo.Pending);

        // Friday: the water ticket is now overdue, and overdue desks sort to the top.
        world.Clock.Set(new DateTimeOffset(2026, 3, 6, 3, 30, 0, TimeSpan.Zero));
        lines = await job.BuildAsync();
        Assert.Equal(1, lines.Single(l => l.OfficerCode == world.Talati.Code).Breached);
        Assert.True(lines[0].Breached >= lines[^1].Breached);
    }
}
