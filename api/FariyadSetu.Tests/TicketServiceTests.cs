using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Tests;

/// <summary>
/// End to end through the ticket pipeline: a complaint arrives, gets classified, routed,
/// worked on and finished - with a ticket_event row for every step.
/// </summary>
public class TicketServiceTests
{
    private static CreateTicketRequest Complaint(
        TestWorld world, string? subCategoryCode, string mobile = "9876543210") =>
        new("અમારા ગામમાં ત્રણ દિવસથી પાણી નથી આવતું",
            mobile, "નમૂના નાગરિક", world.Village.Code, null, subCategoryCode,
            TicketChannel.CitizenApp, null);

    [Fact]
    public async Task A_classified_complaint_is_numbered_routed_and_assigned()
    {
        using var world = new TestWorld();

        var ticket = await world.Tickets().CreateAsync(Complaint(world, world.WaterNoSupply.Code));

        Assert.True(TicketNumber.IsValid(ticket.TicketNo), $"{ticket.TicketNo} is not BTD-YY-NNNNN");
        Assert.Equal(TicketStatus.Assigned, ticket.Status);
        Assert.Equal(world.Talati.Id, ticket.AssignedOfficerId);
        Assert.Equal(world.WaterBranch.Id, ticket.AssignedBranchId);
        Assert.Equal(Priority.P1, ticket.Priority);
        Assert.Equal(2, ticket.SlaDays);
        Assert.NotNull(ticket.DueAt);
    }

    [Fact]
    public async Task An_unclassified_complaint_waits_in_the_triage_queue()
    {
        using var world = new TestWorld();

        var ticket = await world.Tickets().CreateAsync(Complaint(world, subCategoryCode: null));

        Assert.Equal(TicketStatus.Triage, ticket.Status);
        Assert.Null(ticket.AssignedOfficerId);
        Assert.Null(ticket.DueAt);

        // The confidence that put it there is recorded, not thrown away.
        var prediction = await world.Db.AiPredictions.SingleAsync(p => p.TicketId == ticket.Id);
        Assert.Equal(0.0, prediction.Confidence);
    }

    [Fact]
    public async Task An_operator_can_classify_a_triage_ticket_and_it_routes_normally()
    {
        using var world = new TestWorld();
        var service = world.Tickets();

        var ticket = await service.CreateAsync(Complaint(world, subCategoryCode: null));
        Assert.Equal(TicketStatus.Triage, ticket.Status);

        await service.TriageAsync(ticket.Id, world.WaterNoSupply.Code, world.Talati);

        Assert.Equal(TicketStatus.Assigned, ticket.Status);
        Assert.Equal(world.Talati.Id, ticket.AssignedOfficerId);

        // The timeline must show the human decided, not the machine.
        var classified = await world.Db.TicketEvents
            .Where(e => e.TicketId == ticket.Id && e.Type == TicketEventType.Classified)
            .SingleAsync();
        Assert.Equal(ActorKind.Officer, classified.ActorKind);
        Assert.Equal(world.Talati.Id, classified.ActorOfficerId);
    }

    [Fact]
    public async Task The_mobile_number_is_stored_encrypted_and_never_in_the_clear()
    {
        using var world = new TestWorld();

        await world.Tickets().CreateAsync(Complaint(world, world.WaterNoSupply.Code));

        var citizen = await world.Db.Citizens.SingleAsync();
        Assert.Equal("3210", citizen.MobileLast4);
        Assert.NotEmpty(citizen.MobileEnc);
        Assert.Equal("9876543210", world.Protector.Unprotect(citizen.MobileEnc));
        Assert.Equal("XXXXXX3210", world.Protector.MaskFromLast4(citizen.MobileLast4));
    }

    [Fact]
    public async Task The_same_citizen_complaining_twice_is_one_citizen_row()
    {
        using var world = new TestWorld();
        var service = world.Tickets();

        await service.CreateAsync(Complaint(world, world.WaterNoSupply.Code, "9876543210"));
        await service.CreateAsync(Complaint(world, world.RoadDamaged.Code, "+91 98765 43210"));

        Assert.Equal(1, await world.Db.Citizens.CountAsync());
        Assert.Equal(2, await world.Db.Tickets.CountAsync());
    }

    [Fact]
    public async Task Every_step_of_the_life_of_a_ticket_is_written_to_the_audit_trail()
    {
        using var world = new TestWorld();
        var service = world.Tickets();

        var ticket = await service.CreateAsync(Complaint(world, world.WaterNoSupply.Code));
        await service.ApplyActionAsync(ticket.Id, world.Talati, new TicketActionRequest("start", null, null, null, null));
        await service.ApplyActionAsync(ticket.Id, world.Talati,
            new TicketActionRequest("resolve", null, null, null, "નવી મોટર બેસાડી, પાણી ચાલુ"));

        Assert.Equal(TicketStatus.Resolved, ticket.Status);
        Assert.Equal("નવી મોટર બેસાડી, પાણી ચાલુ", ticket.ResolutionRemark);

        var types = await world.Db.TicketEvents
            .Where(e => e.TicketId == ticket.Id)
            .OrderBy(e => e.CreatedAt)
            .Select(e => e.Type)
            .ToListAsync();

        Assert.Contains(TicketEventType.Created, types);
        Assert.Contains(TicketEventType.Classified, types);
        Assert.Contains(TicketEventType.Routed, types);
        Assert.Contains(TicketEventType.StatusChanged, types);
    }

    [Fact]
    public async Task Resolving_without_a_remark_is_refused()
    {
        using var world = new TestWorld();
        var service = world.Tickets();

        var ticket = await service.CreateAsync(Complaint(world, world.WaterNoSupply.Code));
        await service.ApplyActionAsync(ticket.Id, world.Talati, new TicketActionRequest("start", null, null, null, null));

        await Assert.ThrowsAsync<ValidationFailedException>(() =>
            service.ApplyActionAsync(ticket.Id, world.Talati,
                new TicketActionRequest("resolve", null, null, null, Remark: null)));
    }

    [Fact]
    public async Task An_illegal_action_for_the_current_status_is_refused()
    {
        using var world = new TestWorld();
        var service = world.Tickets();

        var ticket = await service.CreateAsync(Complaint(world, world.WaterNoSupply.Code));

        // Assigned, not InProgress - you cannot resolve work nobody has started.
        await Assert.ThrowsAsync<InvalidStatusTransitionException>(() =>
            service.ApplyActionAsync(ticket.Id, world.Talati,
                new TicketActionRequest("resolve", null, null, null, "done")));
    }

    [Fact]
    public async Task A_thumbs_down_inside_the_window_reopens_the_ticket_with_the_same_SLA()
    {
        using var world = new TestWorld();
        var service = world.Tickets();

        var ticket = await service.CreateAsync(Complaint(world, world.WaterNoSupply.Code));
        await service.ApplyActionAsync(ticket.Id, world.Talati, new TicketActionRequest("start", null, null, null, null));
        await service.ApplyActionAsync(ticket.Id, world.Talati,
            new TicketActionRequest("resolve", null, null, null, "થઈ ગયું"));

        world.Clock.Advance(TimeSpan.FromDays(2));
        await service.AddFeedbackAsync(ticket.Id, isSatisfied: false, rating: null, comment: "હજુ પાણી નથી");

        Assert.Equal(TicketStatus.Assigned, ticket.Status);   // Reopened, then straight back to an officer
        Assert.Equal(1, ticket.ReopenCount);
        Assert.Equal(2, ticket.SlaDays);                      // same SLA as the first time
        Assert.Null(ticket.ResolvedAt);
    }

    [Fact]
    public async Task A_thumbs_down_after_the_window_is_recorded_but_does_not_reopen()
    {
        using var world = new TestWorld();
        var service = world.Tickets();

        var ticket = await service.CreateAsync(Complaint(world, world.WaterNoSupply.Code));
        await service.ApplyActionAsync(ticket.Id, world.Talati, new TicketActionRequest("start", null, null, null, null));
        await service.ApplyActionAsync(ticket.Id, world.Talati,
            new TicketActionRequest("resolve", null, null, null, "થઈ ગયું"));

        world.Clock.Advance(TimeSpan.FromDays(TicketService.ReopenWindowDays + 1));
        await service.AddFeedbackAsync(ticket.Id, isSatisfied: false, rating: null, comment: null);

        Assert.Equal(TicketStatus.Resolved, ticket.Status);
        Assert.Equal(0, ticket.ReopenCount);
        Assert.Equal(1, await world.Db.Feedbacks.CountAsync());
    }

    [Fact]
    public async Task A_fallen_wire_is_forwarded_to_the_electricity_company_and_still_tracked()
    {
        using var world = new TestWorld();

        var ticket = await world.Tickets().CreateAsync(new CreateTicketRequest(
            "વીજળીનો વાયર તૂટીને રસ્તા પર પડ્યો છે", "9876543210", null,
            world.Village.Code, null, world.FallenWire.Code, TicketChannel.CitizenApp, null));

        Assert.Equal(TicketStatus.Forwarded, ticket.Status);
        Assert.Equal(Priority.P1, ticket.Priority);
        Assert.NotNull(ticket.DueAt);            // forwarded is not forgotten
        Assert.Equal(world.ElectricityContact.Id, ticket.AssignedOfficerId);
    }

    [Fact]
    public async Task Re_routing_needs_a_reason_and_a_branch()
    {
        using var world = new TestWorld();
        var service = world.Tickets();
        var ticket = await service.CreateAsync(Complaint(world, world.WaterNoSupply.Code));

        await Assert.ThrowsAsync<ValidationFailedException>(() =>
            service.ApplyActionAsync(ticket.Id, world.Talati,
                new TicketActionRequest("reroute", Note: "wrong branch", BranchCode: null, null, null)));

        await Assert.ThrowsAsync<ValidationFailedException>(() =>
            service.ApplyActionAsync(ticket.Id, world.Talati,
                new TicketActionRequest("reroute", Note: null, BranchCode: "construction", null, null)));
    }

    [Fact]
    public async Task Re_routing_twice_hands_the_ticket_to_the_TDO()
    {
        using var world = new TestWorld();
        var service = world.Tickets();
        var ticket = await service.CreateAsync(Complaint(world, world.WaterNoSupply.Code));

        await service.ApplyActionAsync(ticket.Id, world.Talati,
            new TicketActionRequest("reroute", "આ અમારી શાખાનું કામ નથી", "construction", null, null));
        Assert.Equal(1, ticket.RerouteCount);
        Assert.Equal(world.ConstructionOfficer.Id, ticket.AssignedOfficerId);

        await service.ApplyActionAsync(ticket.Id, world.ConstructionOfficer,
            new TicketActionRequest("reroute", "આ પણ અમારું નથી", "water_supply", null, null));

        Assert.Equal(2, ticket.RerouteCount);
        Assert.Equal(world.Tdo.Id, ticket.AssignedOfficerId);

        var escalation = await world.Db.TicketEvents
            .Where(e => e.TicketId == ticket.Id && e.Type == TicketEventType.Escalated)
            .ToListAsync();
        Assert.Single(escalation);
    }
}
