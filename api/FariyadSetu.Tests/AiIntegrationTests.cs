using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Tests;

/// <summary>
/// What the API does with the AI service's answers (Step 4): route on confidence, honour
/// safety priorities, fall back when the service is down, and link duplicates.
/// </summary>
public class AiIntegrationTests
{
    private static readonly DateTimeOffset Now = new(2026, 3, 2, 9, 0, 0, TimeSpan.Zero);
    private const string Demo = "અમારા ગામમાં ત્રણ દિવસથી પાણી નથી આવતું";

    private static CreateTicketRequest Typed(TestWorld w, string text, string? village = null, string? sub = null, string mobile = "9876543210") =>
        new(text, mobile, null, village ?? w.Village.Code, null, sub, TicketChannel.CitizenApp, null);

    // ---------------------------------------------------------------- classification

    [Fact]
    public async Task A_confident_AI_answer_routes_the_ticket_with_no_human()
    {
        using var w = new TestWorld(Now);
        w.Ai.Analyze = _ => FakeAiClient.Answer("water_no_supply", 0.95, "P1", safety: "no_water_3_days");

        var t = await w.Tickets(w.AiAnalyzer()).CreateAsync(Typed(w, Demo));

        Assert.Equal(TicketStatus.Assigned, t.Status);
        Assert.Equal(w.Talati.Id, t.AssignedOfficerId);
        Assert.Equal(Priority.P1, t.Priority);

        var p = await w.Db.AiPredictions.SingleAsync(x => x.TicketId == t.Id);
        Assert.Equal("rules", p.Engine);
        Assert.Equal("no_water_3_days", p.SafetyOverrideCode);
        Assert.Equal(0.95, p.Confidence);
    }

    [Fact]
    public async Task An_unsure_AI_answer_goes_to_triage_with_its_suggestions_kept()
    {
        using var w = new TestWorld(Now);
        w.Ai.Analyze = _ => FakeAiClient.Answer("road_damaged", 0.47);

        var t = await w.Tickets(w.AiAnalyzer()).CreateAsync(Typed(w, "લાઇટ નથી અને રસ્તો ખરાબ"));

        Assert.Equal(TicketStatus.Triage, t.Status);
        var p = await w.Db.AiPredictions.SingleAsync(x => x.TicketId == t.Id);
        Assert.Single(TicketMapper.SuggestionsFrom(p.RawJson));
    }

    [Fact]
    public async Task A_citizen_who_says_the_subject_is_wrong_goes_to_a_human_however_sure_the_AI_is()
    {
        using var w = new TestWorld(Now);
        w.Ai.Analyze = _ => FakeAiClient.Answer("water_no_supply", 0.95, "P1");

        var t = await w.Tickets(w.AiAnalyzer()).CreateAsync(Typed(w, Demo) with { CitizenAskedReview = true });

        Assert.Equal(TicketStatus.Triage, t.Status);
        Assert.True(t.CitizenAskedReview);
        Assert.Null(t.AssignedOfficerId);
        var e = await w.Db.TicketEvents.Where(x => x.TicketId == t.Id && x.ToStatus == TicketStatus.Triage).SingleAsync();
        Assert.Contains("નાગરિકે", e.Note);

        // The AI's guess is still kept, so the operator sees it among the suggestions.
        var p = await w.Db.AiPredictions.SingleAsync(x => x.TicketId == t.Id);
        Assert.Equal("water_no_supply", TicketMapper.SuggestionsFrom(p.RawJson).First().SubCategoryCode);
    }

    [Fact]
    public async Task A_safety_priority_from_the_AI_beats_a_relaxed_routing_rule()
    {
        using var w = new TestWorld(Now);
        // Road damage is P3 in the rules table; the AI found a danger word and says P1.
        w.Ai.Analyze = _ => FakeAiClient.Answer("road_damaged", 0.9, "P1");

        var t = await w.Tickets(w.AiAnalyzer()).CreateAsync(Typed(w, "રસ્તો તૂટ્યો, વાયર પડ્યો"));

        Assert.Equal(Priority.P1, t.Priority);
    }

    [Fact]
    public async Task An_AI_that_under_rates_a_complaint_cannot_lower_the_rules_priority()
    {
        using var w = new TestWorld(Now);
        w.Ai.Analyze = _ => FakeAiClient.Answer("water_no_supply", 0.9, "P3");   // rule says P1

        var t = await w.Tickets(w.AiAnalyzer()).CreateAsync(Typed(w, Demo));

        Assert.Equal(Priority.P1, t.Priority);
    }

    [Fact]
    public async Task The_operators_choice_stands_but_the_AIs_safety_priority_still_applies()
    {
        using var w = new TestWorld(Now);
        w.Ai.Analyze = _ => FakeAiClient.Answer("water_contaminated", 0.6, "P1", safety: "fallen_live_wire");

        var t = await w.Tickets(w.AiAnalyzer()).CreateAsync(Typed(w, "...", sub: w.RoadDamaged.Code));

        Assert.Equal(w.RoadDamaged.Id, t.SubCategoryId);    // the human picked roads
        Assert.Equal(Priority.P1, t.Priority);              // but it is dangerous
        Assert.Equal(TicketStatus.Assigned, t.Status);
        Assert.Equal("manual+rules", (await w.Db.AiPredictions.SingleAsync()).Engine);
    }

    [Fact]
    public async Task The_AI_can_supply_the_village_when_the_caller_did_not()
    {
        using var w = new TestWorld(Now);
        w.Ai.Analyze = _ => FakeAiClient.Answer("water_no_supply", 0.95, village: w.Village.Code);

        var t = await w.Tickets(w.AiAnalyzer()).CreateAsync(
            new CreateTicketRequest(Demo, "9876543210", null, null, null, null, TicketChannel.Phone, null));

        Assert.Equal(w.Village.Id, t.VillageId);
        Assert.Equal(TicketStatus.Assigned, t.Status);
    }

    [Fact]
    public async Task Romanised_text_is_stored_in_Gujarati_as_well_as_as_typed()
    {
        using var w = new TestWorld(Now);
        w.Ai.Analyze = _ => FakeAiClient.Answer("water_no_supply", 0.95, textGu: "પાણી નથી આવતું");

        var t = await w.Tickets(w.AiAnalyzer()).CreateAsync(Typed(w, "pani nathi aavtu"));

        Assert.Equal("pani nathi aavtu", t.TextOriginal);
        Assert.Equal("પાણી નથી આવતું", t.TextGu);
    }

    // ---------------------------------------------------------------- the AI service is down

    [Fact]
    public async Task With_the_AI_service_down_a_complaint_is_still_filed_and_waits_for_a_human()
    {
        using var w = new TestWorld(Now);
        w.Ai.Down = true;

        var t = await w.Tickets(w.AiAnalyzer()).CreateAsync(Typed(w, Demo));

        Assert.True(TicketNumber.IsValid(t.TicketNo));
        Assert.Equal(TicketStatus.Triage, t.Status);
        Assert.Equal("ai-unavailable", (await w.Db.AiPredictions.SingleAsync()).Engine);
    }

    [Fact]
    public async Task With_the_AI_service_down_an_operator_classified_complaint_still_routes()
    {
        using var w = new TestWorld(Now);
        w.Ai.Down = true;

        var t = await w.Tickets(w.AiAnalyzer()).CreateAsync(Typed(w, Demo, sub: w.WaterNoSupply.Code));

        Assert.Equal(TicketStatus.Assigned, t.Status);
        Assert.Empty(await w.Db.TicketEmbeddings.ToListAsync());   // duplicate check skipped, not failed
    }

    // ---------------------------------------------------------------- duplicates

    [Fact]
    public async Task A_second_identical_complaint_from_the_same_village_is_linked_to_the_first()
    {
        using var w = new TestWorld(Now);
        var service = w.Tickets();
        var first = await service.CreateAsync(Typed(w, Demo, sub: w.WaterNoSupply.Code, mobile: "9876543210"));

        w.Clock.Advance(TimeSpan.FromHours(3));
        var second = await service.CreateAsync(Typed(w, Demo, sub: w.WaterNoSupply.Code, mobile: "9123456789"));

        Assert.Equal(first.Id, second.DuplicateOfId);
        Assert.Null(first.DuplicateOfId);

        // Same desk, same deadline - and only the original escalates.
        Assert.Equal(first.AssignedOfficerId, second.AssignedOfficerId);
        Assert.Equal(first.DueAt, second.DueAt);
        Assert.NotNull(first.NextCheckAt);
        Assert.Null(second.NextCheckAt);

        // Both timelines say so.
        Assert.Equal(1, await w.Db.TicketEvents.CountAsync(e => e.TicketId == first.Id && e.Type == TicketEventType.DuplicateLinked));
        Assert.Equal(1, await w.Db.TicketEvents.CountAsync(e => e.TicketId == second.Id && e.Type == TicketEventType.DuplicateLinked));

        // Both vectors kept, so a third complaint can be compared with either.
        Assert.Equal(2, await w.Db.TicketEmbeddings.CountAsync());
    }

    [Fact]
    public async Task The_citizen_of_the_copy_is_told_which_ticket_to_follow()
    {
        using var w = new TestWorld(Now);
        var service = w.Tickets();
        await service.CreateAsync(Typed(w, Demo, sub: w.WaterNoSupply.Code));
        var bus = w.Bus.Subscribe("test");

        await service.CreateAsync(Typed(w, Demo, sub: w.WaterNoSupply.Code, mobile: "9123456789"));

        var linked = Assert.Single(TestWorld.Drain(bus), e => e.Kind == "duplicate_linked");
        Assert.True(linked.NotifyCitizen);
        Assert.Equal("duplicate_linked", linked.TemplateKey);
    }

    [Fact]
    public async Task A_different_complaint_about_the_same_subject_is_not_linked()
    {
        using var w = new TestWorld(Now);
        var service = w.Tickets();
        await service.CreateAsync(Typed(w, Demo, sub: w.WaterNoSupply.Code));

        var other = await service.CreateAsync(Typed(w, "નળ સાવ બંધ છે", sub: w.WaterNoSupply.Code, mobile: "9123456789"));

        Assert.Null(other.DuplicateOfId);
        Assert.NotNull(other.NextCheckAt);          // it has its own clock
    }

    [Fact]
    public async Task Only_same_village_same_subject_complaints_are_even_compared()
    {
        using var w = new TestWorld(Now);
        var service = w.Tickets();
        await service.CreateAsync(Typed(w, Demo, sub: w.WaterNoSupply.Code));
        await service.CreateAsync(Typed(w, Demo, sub: w.RoadDamaged.Code, mobile: "9000000001"));   // other subject

        w.Ai.SimilarCalls.Clear();
        await service.CreateAsync(Typed(w, Demo, sub: w.WaterNoSupply.Code, mobile: "9000000002"));

        // Of the two earlier tickets, the SQL pre-filter passed only the water one.
        Assert.Equal(1, w.Ai.SimilarCalls.Single().Candidates);
    }

    [Fact]
    public async Task A_resolved_original_is_not_linked_to_a_new_report_of_the_same_problem()
    {
        using var w = new TestWorld(Now);
        var service = w.Tickets();
        var first = await service.CreateAsync(Typed(w, Demo, sub: w.WaterNoSupply.Code));
        await service.ApplyActionAsync(first.Id, w.Talati, new TicketActionRequest("start", null, null, null, null));
        await service.ApplyActionAsync(first.Id, w.Talati, new TicketActionRequest("resolve", null, null, null, "મોટર બદલી"));

        // The water stops again: this is a new problem, not a copy of a finished one.
        var again = await service.CreateAsync(Typed(w, Demo, sub: w.WaterNoSupply.Code, mobile: "9123456789"));

        Assert.Null(again.DuplicateOfId);
    }

    [Fact]
    public async Task Complaints_older_than_30_days_are_not_candidates()
    {
        using var w = new TestWorld(Now);
        var service = w.Tickets();
        await service.CreateAsync(Typed(w, Demo, sub: w.WaterNoSupply.Code));

        w.Clock.Advance(TimeSpan.FromDays(DuplicateDetector.WindowDays + 1));
        var later = await service.CreateAsync(Typed(w, Demo, sub: w.WaterNoSupply.Code, mobile: "9123456789"));

        Assert.Null(later.DuplicateOfId);
    }

    [Fact]
    public async Task A_third_copy_links_to_the_original_not_to_the_second()
    {
        using var w = new TestWorld(Now);
        var service = w.Tickets();
        var first = await service.CreateAsync(Typed(w, Demo, sub: w.WaterNoSupply.Code));
        await service.CreateAsync(Typed(w, Demo, sub: w.WaterNoSupply.Code, mobile: "9000000001"));

        var third = await service.CreateAsync(Typed(w, Demo, sub: w.WaterNoSupply.Code, mobile: "9000000002"));

        Assert.Equal(first.Id, third.DuplicateOfId);
    }

    [Fact]
    public async Task A_more_urgent_second_report_raises_the_original()
    {
        using var w = new TestWorld(Now);
        var service = w.Tickets(w.AiAnalyzer());
        w.Ai.Analyze = _ => FakeAiClient.Answer("road_damaged", 0.9);            // P3 by rule
        var first = await service.CreateAsync(Typed(w, "રસ્તો તૂટી ગયો"));
        Assert.Equal(Priority.P3, first.Priority);

        w.Ai.Analyze = _ => FakeAiClient.Answer("road_damaged", 0.9, "P1");      // now dangerous
        await service.CreateAsync(Typed(w, "રસ્તો તૂટી ગયો", mobile: "9123456789"));

        Assert.Equal(Priority.P1, first.Priority);
    }

    [Theory]
    [InlineData(Priority.P3, null, Priority.P3)]
    [InlineData(Priority.P3, Priority.P1, Priority.P1)]
    [InlineData(Priority.P1, Priority.P3, Priority.P1)]
    [InlineData(Priority.P2, Priority.P2, Priority.P2)]
    public void MoreUrgent_takes_the_higher_priority(Priority a, Priority? b, Priority expected)
    {
        Assert.Equal(expected, TicketService.MoreUrgent(a, b));
    }
}
