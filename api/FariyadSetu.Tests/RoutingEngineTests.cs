using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Services;

namespace FariyadSetu.Tests;

/// <summary>
/// Routing is the part of the system a jury will poke at: does the complaint actually reach
/// the right desk? CLAUDE.md section 4 defines it, and these tests are that definition.
/// </summary>
public class RoutingEngineTests
{
    [Fact]
    public async Task Gram_Panchayat_subjects_go_to_the_Talati_of_that_village()
    {
        using var world = new TestWorld();

        var decision = await world.Routing().RouteAsync(world.WaterNoSupply.Id, world.Village.Id);

        Assert.Equal(RoutingLevel.GramPanchayat, decision.Level);
        Assert.Equal(world.WaterBranch.Id, decision.BranchId);
        Assert.Equal(world.GramPanchayat.Id, decision.JurisdictionId);
        Assert.Equal(world.Talati.Id, decision.OfficerId);
        Assert.Equal(2, decision.SlaDays);
        Assert.Equal(Priority.P1, decision.Priority);
        Assert.Equal(TicketStatus.Assigned, decision.Status);
    }

    [Fact]
    public async Task Taluka_subjects_climb_to_the_taluka_branch_officer()
    {
        using var world = new TestWorld();

        var decision = await world.Routing().RouteAsync(world.RoadDamaged.Id, world.Village.Id);

        Assert.Equal(RoutingLevel.Taluka, decision.Level);
        Assert.Equal(world.Taluka.Id, decision.JurisdictionId);
        Assert.Equal(world.ConstructionOfficer.Id, decision.OfficerId);
        Assert.Equal(15, decision.SlaDays);
    }

    [Fact]
    public async Task District_subjects_climb_all_the_way_to_the_district_branch()
    {
        using var world = new TestWorld();

        var decision = await world.Routing().RouteAsync(world.PensionOldAge.Id, world.Village.Id);

        Assert.Equal(RoutingLevel.District, decision.Level);
        Assert.Equal(world.District.Id, decision.JurisdictionId);
        Assert.Equal(world.SocialJusticeOfficer.Id, decision.OfficerId);
        Assert.Equal(21, decision.SlaDays);
    }

    [Fact]
    public async Task External_subjects_become_Forwarded_but_keep_their_own_SLA()
    {
        using var world = new TestWorld();

        var decision = await world.Routing().RouteAsync(world.FallenWire.Id, world.Village.Id);

        Assert.Equal(RoutingLevel.External, decision.Level);
        Assert.Equal(TicketStatus.Forwarded, decision.Status);
        Assert.Equal(world.ElectricityContact.Id, decision.OfficerId);
        Assert.Equal(1, decision.SlaDays);
        Assert.Equal(Priority.P1, decision.Priority);
    }

    [Fact]
    public async Task A_subject_with_no_rule_is_an_error_we_can_read()
    {
        using var world = new TestWorld();

        var ex = await Assert.ThrowsAsync<RoutingException>(
            () => world.Routing().RouteAsync(world.NoRuleSubject.Id, world.Village.Id));

        Assert.Contains("sla.csv", ex.Message);
    }

    [Fact]
    public async Task An_unknown_village_is_an_error_we_can_read()
    {
        using var world = new TestWorld();

        await Assert.ThrowsAsync<RoutingException>(
            () => world.Routing().RouteAsync(world.WaterNoSupply.Id, Guid.NewGuid()));
    }

    [Fact]
    public async Task Falls_back_to_the_TDO_when_no_officer_holds_that_branch_in_the_taluka()
    {
        using var world = new TestWorld();

        // The construction officer leaves; nobody else holds that branch here.
        world.ConstructionOfficer.IsActive = false;
        await world.Db.SaveChangesAsync();

        var decision = await world.Routing().RouteAsync(world.RoadDamaged.Id, world.Village.Id);

        Assert.Equal(world.Tdo.Id, decision.OfficerId);
    }

    [Fact]
    public async Task The_first_reroute_is_the_officers_own_decision()
    {
        using var world = new TestWorld();
        var ticket = await CreateRoutedTicketAsync(world, world.WaterNoSupply.Code);

        Assert.Equal(0, ticket.RerouteCount);

        var decision = await world.Routing().RerouteAsync(ticket, world.ConstructionBranch.Id);

        Assert.Equal(world.ConstructionOfficer.Id, decision.OfficerId);
        Assert.NotEqual(world.Tdo.Id, decision.OfficerId);
    }

    [Fact]
    public async Task The_second_reroute_goes_to_the_TDO_instead()
    {
        using var world = new TestWorld();
        var ticket = await CreateRoutedTicketAsync(world, world.WaterNoSupply.Code);

        // Pretend the officer has already re-routed it once.
        ticket.RerouteCount = 1;

        var decision = await world.Routing().RerouteAsync(ticket, world.ConstructionBranch.Id);

        Assert.Equal(world.Tdo.Id, decision.OfficerId);
        Assert.Contains("Taluka Development Officer", decision.Explanation);
    }

    [Fact]
    public async Task A_branch_that_does_not_work_at_this_level_is_pulled_up_to_one_that_does()
    {
        using var world = new TestWorld();
        var ticket = await CreateRoutedTicketAsync(world, world.WaterNoSupply.Code);

        // Social Justice only exists at District level, but the ticket sits at Gram Panchayat.
        var decision = await world.Routing().RerouteAsync(ticket, world.SocialJusticeBranch.Id);

        Assert.Equal(RoutingLevel.District, decision.Level);
        Assert.Equal(world.District.Id, decision.JurisdictionId);
        Assert.Equal(world.SocialJusticeOfficer.Id, decision.OfficerId);
    }

    private static async Task<Ticket> CreateRoutedTicketAsync(TestWorld world, string subCategoryCode)
    {
        return await world.Tickets().CreateAsync(new CreateTicketRequest(
            Text: "પાણી નથી આવતું",
            Mobile: "9876543210",
            CitizenNameGu: null,
            VillageCode: world.Village.Code,
            VillageId: null,
            SubCategoryCode: subCategoryCode,
            Channel: TicketChannel.Operator,
            SwagatRef: null));
    }
}
