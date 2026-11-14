using ClosedXML.Excel;
using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Dtos;
using FariyadSetu.Api.Services;

namespace FariyadSetu.Tests;

/// <summary>
/// The DDO dashboard's numbers (CLAUDE.md section 8, screen 4). Every formula is checked on a
/// handful of hand-made ticket facts where the right answer can be worked out on paper.
/// </summary>
public class DashboardTests
{
    private static readonly DateTimeOffset Now = new(2026, 3, 20, 6, 0, 0, TimeSpan.Zero);

    private static TicketFact Fact(
        string no, double createdDaysAgo = 5, double? dueInDays = 2, double? disposedDaysAgo = null,
        string taluka = "T-BOTAD", string category = "water", string sub = "water_no_supply", string village = "V1",
        bool duplicate = false, int reopen = 0, bool? satisfied = null, string officer = "TAL_1",
        Priority priority = Priority.P2, SlaStage stage = SlaStage.None, int escalation = 0,
        string? engine = "rules", double? confidence = 0.9, string? safety = null, double? pausedDaysAgo = null,
        TicketStatus? status = null)
    {
        var created = Now.AddDays(-createdDaysAgo);
        var disposed = disposedDaysAgo is null ? (DateTimeOffset?)null : Now.AddDays(-disposedDaysAgo.Value);
        return new TicketFact
        {
            TicketId = Guid.NewGuid(), TicketNo = no, CreatedAt = created,
            Status = status ?? (disposed is null ? TicketStatus.Assigned : TicketStatus.Resolved),
            Priority = priority,
            SlaStartedAt = created,
            DueAt = dueInDays is null ? null : Now.AddDays(dueInDays.Value),
            PausedAt = pausedDaysAgo is null ? null : Now.AddDays(-pausedDaysAgo.Value),
            DisposedAt = disposed,
            IsDisposed = disposed is not null,
            IsDuplicate = duplicate,
            ReopenCount = reopen,
            IsSatisfied = satisfied,
            SlaStage = stage, EscalationLevel = escalation,
            TalukaCode = taluka, TalukaNameGu = taluka, CategoryCode = category, SubCategoryCode = sub,
            SubCategoryNameGu = sub, VillageCode = village, VillageNameGu = village, VillageNameEn = village,
            Lat = 22.1, Lng = 71.6,
            OfficerCode = officer, OfficerNameGu = officer, OfficerNameEn = officer, BranchCode = "water_supply",
            AiEngine = engine, AiConfidence = confidence, SafetyOverrideCode = safety,
            RefreshedAt = Now
        };
    }

    // ---------------------------------------------------------------- KPIs

    [Fact]
    public void Within_SLA_counts_disposed_on_time_and_pending_not_yet_overdue()
    {
        var facts = new List<TicketFact>
        {
            Fact("A", dueInDays: -3, disposedDaysAgo: 4),   // disposed a day early   -> within
            Fact("B", dueInDays: -3, disposedDaysAgo: 1),   // disposed 2 days late   -> not
            Fact("C", dueInDays: 2),                        // pending, still in time -> within
            Fact("D", dueInDays: -1),                       // pending, overdue       -> not
        };

        var k = DashboardCalculator.Kpis(facts, Now);

        Assert.Equal(50.0, k.WithinSlaPct);                 // A and C, of four
        Assert.Equal(50.0, k.DisposedOnTimePct);            // A, of the two disposed
        Assert.Equal(1, k.OverdueNow);
        Assert.Equal(2, k.Pending);
        Assert.Equal(2, k.Disposed);
    }

    [Fact]
    public void Counting_only_disposed_tickets_would_hide_the_overdue_ones()
    {
        // Every disposed ticket was on time, but three are rotting past their deadline. The
        // headline must not say 100%.
        var facts = new List<TicketFact>
        {
            Fact("A", dueInDays: -3, disposedDaysAgo: 4),
            Fact("B", dueInDays: -5), Fact("C", dueInDays: -5), Fact("D", dueInDays: -5),
        };

        var k = DashboardCalculator.Kpis(facts, Now);

        Assert.Equal(100.0, k.DisposedOnTimePct);
        Assert.Equal(25.0, k.WithinSlaPct);
    }

    [Fact]
    public void Duplicates_are_demand_but_not_work()
    {
        var facts = new List<TicketFact>
        {
            Fact("A", dueInDays: -1),                      // overdue
            Fact("B", dueInDays: -1, duplicate: true),     // its copy - same desk, same deadline
        };

        var k = DashboardCalculator.Kpis(facts, Now);

        Assert.Equal(2, k.Received);
        Assert.Equal(1, k.Duplicates);
        Assert.Equal(1, k.Pending);                         // not two
        Assert.Equal(1, k.OverdueNow);
        Assert.Equal(0.0, k.WithinSlaPct);
    }

    [Fact]
    public void A_paused_clock_is_judged_where_it_stopped()
    {
        // Due yesterday, but paused three days ago waiting for the citizen: not the office's fault.
        var facts = new List<TicketFact> { Fact("A", dueInDays: -1, pausedDaysAgo: 3, status: TicketStatus.WaitingForCitizen) };

        Assert.Equal(0, DashboardCalculator.Kpis(facts, Now).OverdueNow);
        Assert.Equal(100.0, DashboardCalculator.Kpis(facts, Now).WithinSlaPct);
        Assert.Equal(1, DashboardCalculator.Ageing(facts, Now).Single(b => b.Key == "paused").Count);
    }

    [Fact]
    public void Average_days_reopened_share_and_satisfaction()
    {
        var facts = new List<TicketFact>
        {
            Fact("A", createdDaysAgo: 10, disposedDaysAgo: 6, satisfied: true),            // 4 days
            Fact("B", createdDaysAgo: 10, disposedDaysAgo: 2, satisfied: false, reopen: 1), // 8 days
            Fact("C", dueInDays: 1, reopen: 1),                                             // reopened, pending again
            Fact("D", dueInDays: 1),                                                        // never resolved
        };

        var k = DashboardCalculator.Kpis(facts, Now);

        Assert.Equal(6.0, k.AvgDaysToDispose);
        Assert.Equal(66.7, k.ReopenedPct);                  // B and C, of the three ever resolved
        Assert.Equal(50.0, k.SatisfactionPct);
        Assert.Equal(2, k.FeedbackCount);
    }

    [Fact]
    public void An_empty_period_gives_dashes_not_zeroes_or_crashes()
    {
        var k = DashboardCalculator.Kpis(new List<TicketFact>(), Now);

        Assert.Equal(0, k.Received);
        Assert.Null(k.WithinSlaPct);
        Assert.Null(k.AvgDaysToDispose);
        Assert.Null(k.SatisfactionPct);
    }

    [Fact]
    public void A_ticket_still_in_triage_has_no_deadline_and_is_left_out_of_the_SLA_share()
    {
        var facts = new List<TicketFact> { Fact("A", dueInDays: null, status: TicketStatus.Triage), Fact("B", dueInDays: 2) };

        Assert.Equal(100.0, DashboardCalculator.Kpis(facts, Now).WithinSlaPct);
        Assert.Equal(1, DashboardCalculator.Ageing(facts, Now).Single(b => b.Key == "triage").Count);
    }

    // ---------------------------------------------------------------- the other widgets

    [Fact]
    public void Ageing_buckets_follow_the_escalation_ladder()
    {
        // Ten-day windows: created N days ago, due 10 - N days from now.
        var facts = new List<TicketFact>
        {
            Fact("lt50", createdDaysAgo: 2, dueInDays: 8),
            Fact("50to80", createdDaysAgo: 6, dueInDays: 4),
            Fact("80to100", createdDaysAgo: 9, dueInDays: 1),
            Fact("overdue", createdDaysAgo: 11, dueInDays: -1, stage: SlaStage.BreachedL1, escalation: 1),
            Fact("l2", createdDaysAgo: 15, dueInDays: -5, stage: SlaStage.BreachedL2, escalation: 2),
            Fact("done", createdDaysAgo: 15, dueInDays: -5, disposedDaysAgo: 7),
        };

        var buckets = DashboardCalculator.Ageing(facts, Now).ToDictionary(b => b.Key, b => b.Count);

        Assert.Equal(1, buckets["lt50"]);
        Assert.Equal(1, buckets["50to80"]);
        Assert.Equal(1, buckets["80to100"]);
        Assert.Equal(1, buckets["overdue"]);
        Assert.Equal(1, buckets["l2"]);
        Assert.Equal(5, buckets.Values.Sum());              // the finished one is not pending work
    }

    [Fact]
    public void The_matrix_has_a_cell_for_every_taluka_and_category_even_empty_ones()
    {
        var talukas = new[] { new MatrixAxisDto("T-BOTAD", "બોટાદ", "Botad"), new MatrixAxisDto("T-RANPUR", "રાણપુર", "Ranpur") };
        var cats = new[] { new MatrixAxisDto("water", "પાણી", "Water"), new MatrixAxisDto("roads", "રસ્તા", "Roads") };
        var facts = new List<TicketFact>
        {
            Fact("A", taluka: "T-BOTAD", category: "water", dueInDays: -1),
            Fact("B", taluka: "T-BOTAD", category: "water", disposedDaysAgo: 1),
            Fact("C", taluka: "T-RANPUR", category: "roads"),
        };

        var m = DashboardCalculator.Matrix(facts, Now, talukas, cats);

        Assert.Equal(4, m.Cells.Count);
        var bw = m.Cells.Single(c => c.TalukaCode == "T-BOTAD" && c.CategoryCode == "water");
        Assert.Equal((2, 1, 1), (bw.Total, bw.Pending, bw.Overdue));
        Assert.Equal(0, m.Cells.Single(c => c.TalukaCode == "T-RANPUR" && c.CategoryCode == "water").Total);
    }

    [Fact]
    public void Pendency_is_worst_first_overdue_before_volume()
    {
        var facts = new List<TicketFact>
        {
            Fact("A1", officer: "BUSY"), Fact("A2", officer: "BUSY"), Fact("A3", officer: "BUSY"),   // 3 pending, none overdue
            Fact("B1", officer: "LATE", dueInDays: -2),                                            // 1 pending, overdue
            Fact("C1", officer: "DONE", disposedDaysAgo: 1),                                       // nothing pending
        };

        var rows = DashboardCalculator.PendencyByOfficer(facts, Now);

        Assert.Equal(new[] { "LATE", "BUSY" }, rows.Select(r => r.Key));
        Assert.Equal(3, rows[1].Pending);
    }

    [Fact]
    public void A_hotspot_is_the_same_problem_in_the_same_village_three_times_or_more()
    {
        var facts = new List<TicketFact>
        {
            Fact("1", village: "GAD-3"), Fact("2", village: "GAD-3"), Fact("3", village: "GAD-3", duplicate: true),
            Fact("4", village: "GAD-3", sub: "water_contaminated"),           // different problem
            Fact("5", village: "BOT-1"), Fact("6", village: "BOT-1"),         // only twice
        };

        var spot = Assert.Single(DashboardCalculator.Hotspots(facts));
        Assert.Equal(("GAD-3", "water_no_supply"), (spot.VillageCode, spot.SubCategoryCode));
        Assert.Equal(3, spot.Complaints);                                     // copies count: they ARE complaints
        Assert.Equal(1, spot.Duplicates);
        Assert.Equal(2, spot.Pending);                                        // but not as separate work
    }

    [Fact]
    public void AI_health_counts_auto_routing_by_engine_family()
    {
        var facts = new List<TicketFact>
        {
            Fact("A", engine: "rules", confidence: 0.95),
            Fact("B", engine: "rules", confidence: 0.50),                     // went to triage
            Fact("C", engine: "manual+rules", confidence: 1.0),               // an operator chose
            Fact("D", engine: "gemini", confidence: 0.90, safety: "fallen_live_wire"),
            Fact("E", engine: "ai-unavailable", confidence: 0, status: TicketStatus.Triage),
        };

        var ai = DashboardCalculator.AiHealth(facts, service: null);

        Assert.Equal(5, ai.Analysed);
        Assert.Equal(40.0, ai.AutoRoutePct);                                  // A and D
        Assert.Equal(0.783, ai.AvgConfidence);                                // A, B, D - not the operator's 1.0
        Assert.Equal(1, ai.TriageBacklog);
        Assert.Equal(1, ai.SafetyOverrides);
        Assert.Equal(2, ai.Engines.Single(e => e.Engine == "rules").Count);
        Assert.Equal(1, ai.Engines.Single(e => e.Engine == "llm").Count);
    }

    // ---------------------------------------------------------------- reports

    private static DashboardDto SampleDashboard(List<TicketFact> facts)
    {
        var talukas = new[] { new MatrixAxisDto("T-BOTAD", "બોટાદ", "Botad") };
        var cats = new[] { new MatrixAxisDto("water", "પાણી પુરવઠો", "Water supply") };
        return new DashboardDto(
            new DashboardFilterDto(new DateOnly(2026, 3, 14), new DateOnly(2026, 3, 20), null, null, null, false),
            Now,
            DashboardCalculator.Kpis(facts, Now),
            DashboardCalculator.Ageing(facts, Now),
            DashboardCalculator.Matrix(facts, Now, talukas, cats),
            DashboardCalculator.Heatmap(facts, Now),
            DashboardCalculator.PendencyByOfficer(facts, Now),
            DashboardCalculator.PendencyByBranch(facts, Now),
            DashboardCalculator.Hotspots(facts),
            DashboardCalculator.AiHealth(facts, null));
    }

    [Fact]
    public void The_weekly_PDF_is_a_real_PDF()
    {
        var facts = new List<TicketFact> { Fact("A"), Fact("B", dueInDays: -1), Fact("C", disposedDaysAgo: 1), Fact("D") };

        var pdf = DashboardReports.WeeklyPdf(SampleDashboard(facts), Now);

        Assert.True(pdf.Length > 1000);
        Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(pdf, 0, 5));
    }

    [Fact]
    public void The_weekly_PDF_copes_with_an_empty_week()
    {
        var pdf = DashboardReports.WeeklyPdf(SampleDashboard(new List<TicketFact>()), Now);
        Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(pdf, 0, 5));
    }

    [Theory]
    [InlineData("pendency-officer")]
    [InlineData("pendency-branch")]
    [InlineData("hotspots")]
    [InlineData("matrix")]
    [InlineData("villages")]
    [InlineData("ageing")]
    [InlineData("tickets")]
    public void Every_list_exports_as_an_xlsx_that_opens(string list)
    {
        var facts = new List<TicketFact> { Fact("A"), Fact("B"), Fact("C"), Fact("D", dueInDays: -1) };

        var bytes = DashboardReports.Excel(list, SampleDashboard(facts), facts, Now);

        using var wb = new XLWorkbook(new MemoryStream(bytes));
        var ws = wb.Worksheets.Single();
        Assert.False(ws.Cell(1, 1).IsEmpty());
    }

    [Fact]
    public void The_tickets_export_carries_no_citizen_data()
    {
        var facts = new List<TicketFact> { Fact("BTD-26-00001") };

        var bytes = DashboardReports.Excel("tickets", SampleDashboard(facts), facts, Now);

        using var wb = new XLWorkbook(new MemoryStream(bytes));
        var text = string.Join("|", wb.Worksheets.Single().CellsUsed().Select(c => c.GetString()));
        Assert.Contains("BTD-26-00001", text);
        Assert.DoesNotContain("XXXXXX", text);          // not even a masked mobile
        Assert.DoesNotContain("mobile", text, StringComparison.OrdinalIgnoreCase);
    }
}
