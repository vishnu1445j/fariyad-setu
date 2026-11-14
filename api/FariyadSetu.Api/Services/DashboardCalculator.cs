using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Dtos;

namespace FariyadSetu.Api.Services;

/// <summary>
/// Every number on the DDO dashboard, from a list of ticket facts. Pure: no database, no
/// clock of its own - "now" is passed in - so each formula is unit-tested exactly as it runs.
///
/// Two populations, on purpose:
///   all facts   demand - what citizens raised. Received, the heat map, hotspots.
///   work units  facts that are not duplicates. A duplicate shares the original's officer and
///               deadline (Step 4), so counting it in pendency or SLA would count one piece of
///               work twice.
/// </summary>
public static class DashboardCalculator
{
    /// <summary>A hotspot is the same problem in the same village, this many times in the period.</summary>
    public const int HotspotMinimum = 3;

    public static IEnumerable<TicketFact> WorkUnits(IEnumerable<TicketFact> facts) => facts.Where(f => !f.IsDuplicate);

    /// <summary>Has the deadline passed? A paused clock is judged at the moment it stopped.</summary>
    public static bool IsOverdue(TicketFact f, DateTimeOffset now) =>
        !f.IsDisposed && f.DueAt is { } due && (f.PausedAt ?? now) > due;

    /// <summary>Disposed by the deadline, or still inside it. Null when there is no deadline (triage).</summary>
    public static bool? IsWithinSla(TicketFact f, DateTimeOffset now)
    {
        if (f.DueAt is not { } due) return null;
        return f.IsDisposed
            ? f.DisposedAt is { } d && d <= due
            : (f.PausedAt ?? now) <= due;
    }

    public static double FractionUsed(TicketFact f, DateTimeOffset now)
    {
        if (f.DueAt is not { } due) return 0;
        var start = f.SlaStartedAt ?? f.CreatedAt;
        var window = (due - start).TotalSeconds;
        if (window <= 0) return (f.PausedAt ?? now) >= due ? 1 : 0;
        var at = f.IsDisposed ? f.DisposedAt ?? now : f.PausedAt ?? now;
        return Math.Max(0, (at - start).TotalSeconds / window);
    }

    private static double? Pct(int part, int whole) => whole == 0 ? null : Math.Round(100.0 * part / whole, 1);

    // ---------------------------------------------------------------- KPIs

    public static KpiDto Kpis(IReadOnlyList<TicketFact> facts, DateTimeOffset now)
    {
        var work = WorkUnits(facts).ToList();
        var disposed = work.Where(f => f.IsDisposed).ToList();
        var pending = work.Where(f => !f.IsDisposed).ToList();

        var withDeadline = work.Where(f => f.DueAt is not null).ToList();
        var within = withDeadline.Count(f => IsWithinSla(f, now) == true);

        var disposedWithDeadline = disposed.Where(f => f.DueAt is not null).ToList();
        var disposedOnTime = disposedWithDeadline.Count(f => IsWithinSla(f, now) == true);

        var everResolved = work.Count(f => f.IsDisposed || f.ReopenCount > 0);
        var reopened = work.Count(f => f.ReopenCount > 0);

        var feedback = work.Where(f => f.IsSatisfied is not null).ToList();

        var days = disposed
            .Where(f => f.DisposedAt is not null)
            .Select(f => (f.DisposedAt!.Value - f.CreatedAt).TotalDays)
            .ToList();

        return new KpiDto(
            Received: facts.Count,
            Duplicates: facts.Count(f => f.IsDuplicate),
            Pending: pending.Count,
            Disposed: disposed.Count,
            OverdueNow: pending.Count(f => IsOverdue(f, now)),
            PendingP1: pending.Count(f => f.Priority == Priority.P1),
            WithinSlaPct: Pct(within, withDeadline.Count),
            DisposedOnTimePct: Pct(disposedOnTime, disposedWithDeadline.Count),
            AvgDaysToDispose: days.Count == 0 ? null : Math.Round(days.Average(), 1),
            ReopenedPct: Pct(reopened, everResolved),
            SatisfactionPct: Pct(feedback.Count(f => f.IsSatisfied == true), feedback.Count),
            FeedbackCount: feedback.Count);
    }

    // ---------------------------------------------------------------- SLA ageing

    /// <summary>Pending work by how much of its time is gone - the escalation ladder as a histogram.</summary>
    public static IReadOnlyList<AgeingBucketDto> Ageing(IReadOnlyList<TicketFact> facts, DateTimeOffset now)
    {
        var counts = new Dictionary<string, int>
        {
            ["lt50"] = 0, ["50to80"] = 0, ["80to100"] = 0, ["overdue"] = 0, ["l2"] = 0, ["paused"] = 0, ["triage"] = 0
        };

        foreach (var f in WorkUnits(facts).Where(f => !f.IsDisposed))
        {
            string key;
            if (f.DueAt is null) key = "triage";
            else if (f.PausedAt is not null && !IsOverdue(f, now)) key = "paused";
            else if (IsOverdue(f, now))
                key = f.SlaStage == SlaStage.BreachedL2 || f.EscalationLevel >= 2 ? "l2" : "overdue";
            else
            {
                var used = FractionUsed(f, now);
                key = used < SlaClock.ReminderFraction ? "lt50" : used < SlaClock.WarningFraction ? "50to80" : "80to100";
            }
            counts[key]++;
        }

        return new[]
        {
            new AgeingBucketDto("lt50", "50% થી ઓછો સમય", "Under 50% of time", counts["lt50"]),
            new AgeingBucketDto("50to80", "50–80%", "50–80%", counts["50to80"]),
            new AgeingBucketDto("80to100", "80–100% (મુદત નજીક)", "80–100% (due soon)", counts["80to100"]),
            new AgeingBucketDto("overdue", "મુદત વીતી (L1)", "Overdue (L1)", counts["overdue"]),
            new AgeingBucketDto("l2", "3+ કામકાજના દિવસ મોડું (L2)", "3+ working days late (L2)", counts["l2"]),
            new AgeingBucketDto("paused", "નાગરિકની રાહ", "Waiting for citizen", counts["paused"]),
            new AgeingBucketDto("triage", "ચકાસણી બાકી", "In triage", counts["triage"]),
        };
    }

    // ---------------------------------------------------------------- taluka x category

    public static MatrixDto Matrix(
        IReadOnlyList<TicketFact> facts, DateTimeOffset now,
        IReadOnlyList<MatrixAxisDto> talukas, IReadOnlyList<MatrixAxisDto> categories)
    {
        var cells = new List<MatrixCellDto>();
        foreach (var t in talukas)
        {
            foreach (var c in categories)
            {
                var inCell = facts.Where(f => f.TalukaCode == t.Code && f.CategoryCode == c.Code).ToList();
                var work = WorkUnits(inCell).ToList();
                cells.Add(new MatrixCellDto(t.Code, c.Code,
                    Total: inCell.Count,
                    Pending: work.Count(f => !f.IsDisposed),
                    Overdue: work.Count(f => IsOverdue(f, now))));
            }
        }
        return new MatrixDto(talukas, categories, cells);
    }

    // ---------------------------------------------------------------- heat map

    public static IReadOnlyList<HeatmapPointDto> Heatmap(IReadOnlyList<TicketFact> facts, DateTimeOffset now) =>
        facts.Where(f => f.VillageCode is not null && f.Lat is not null && f.Lng is not null)
            .GroupBy(f => f.VillageCode!)
            .Select(g =>
            {
                var first = g.First();
                var work = WorkUnits(g).ToList();
                return new HeatmapPointDto(
                    g.Key, first.VillageNameGu ?? g.Key, first.VillageNameEn ?? g.Key, first.TalukaNameGu,
                    first.Lat!.Value, first.Lng!.Value,
                    Total: g.Count(),
                    Pending: work.Count(f => !f.IsDisposed),
                    Overdue: work.Count(f => IsOverdue(f, now)),
                    Duplicates: g.Count(f => f.IsDuplicate),
                    TopCategoryCode: g.Where(f => f.CategoryCode is not null)
                        .GroupBy(f => f.CategoryCode).OrderByDescending(x => x.Count()).Select(x => x.Key).FirstOrDefault(),
                    // Every village is sample data until the LGD list arrives - the map must say so.
                    IsSample: true);
            })
            .OrderByDescending(p => p.Total)
            .ToList();

    // ---------------------------------------------------------------- pendency, worst first

    public static IReadOnlyList<PendencyRowDto> PendencyByOfficer(IReadOnlyList<TicketFact> facts, DateTimeOffset now) =>
        Pendency(WorkUnits(facts).Where(f => !f.IsDisposed), now,
            f => f.OfficerCode ?? "-",
            g => (g.First().OfficerNameGu ?? "સોંપાયેલ નથી", g.First().OfficerNameEn ?? "Unassigned",
                  g.First().BranchNameGu, g.First().AssignedJurisdictionNameGu));

    public static IReadOnlyList<PendencyRowDto> PendencyByBranch(IReadOnlyList<TicketFact> facts, DateTimeOffset now) =>
        Pendency(WorkUnits(facts).Where(f => !f.IsDisposed), now,
            f => $"{f.BranchCode ?? "-"}|{f.TalukaCode ?? "-"}",
            g => (g.First().BranchNameGu ?? "શાખા નથી", g.First().BranchNameEn ?? "No branch",
                  g.First().BranchNameGu, g.First().TalukaNameGu));

    private static IReadOnlyList<PendencyRowDto> Pendency(
        IEnumerable<TicketFact> pending, DateTimeOffset now,
        Func<TicketFact, string> key,
        Func<IGrouping<string, TicketFact>, (string Gu, string En, string? Branch, string? Where)> names)
    {
        var today = IndiaTime.DateOf(now);
        return pending
            .GroupBy(key)
            .Select(g =>
            {
                var (gu, en, branch, where) = names(g);
                var withDue = g.Where(f => f.DueAt is not null).ToList();
                return new PendencyRowDto(
                    g.Key, gu, en, branch, where,
                    Pending: g.Count(),
                    Overdue: g.Count(f => IsOverdue(f, now)),
                    DueToday: g.Count(f => f.DueAt is { } d && d >= now && IndiaTime.DateOf(d) == today),
                    AvgPercentUsed: withDue.Count == 0 ? 0 : (int)Math.Round(withDue.Average(f => FractionUsed(f, now)) * 100),
                    OldestCreatedAt: g.Min(f => (DateTimeOffset?)f.CreatedAt));
            })
            // Worst first (CLAUDE.md section 8): most overdue, then most pending, then the oldest.
            .OrderByDescending(r => r.Overdue)
            .ThenByDescending(r => r.Pending)
            .ThenBy(r => r.OldestCreatedAt)
            .ToList();
    }

    // ---------------------------------------------------------------- recurring hotspots

    /// <summary>The same problem in the same village, again and again - where a one-off fix is not enough.</summary>
    public static IReadOnlyList<HotspotDto> Hotspots(IReadOnlyList<TicketFact> facts, int minimum = HotspotMinimum) =>
        facts.Where(f => f.VillageCode is not null && f.SubCategoryCode is not null)
            .GroupBy(f => (f.VillageCode!, f.SubCategoryCode!))
            .Where(g => g.Count() >= minimum)
            .Select(g =>
            {
                var first = g.First();
                return new HotspotDto(
                    g.Key.Item1, first.VillageNameGu ?? "", first.VillageNameEn ?? "", first.TalukaNameGu,
                    g.Key.Item2, first.SubCategoryNameGu ?? "", first.SubCategoryNameEn ?? "", first.CategoryCode,
                    Complaints: g.Count(),
                    Pending: WorkUnits(g).Count(f => !f.IsDisposed),
                    Duplicates: g.Count(f => f.IsDuplicate),
                    P1: g.Count(f => f.Priority == Priority.P1),
                    FirstAt: g.Min(f => f.CreatedAt),
                    LastAt: g.Max(f => f.CreatedAt));
            })
            .OrderByDescending(h => h.Complaints)
            .ThenByDescending(h => h.LastAt)
            .ToList();

    // ---------------------------------------------------------------- AI health

    /// <summary>Which engine answered, folded into the families a DDO cares about.</summary>
    public static string EngineFamily(string? engine) => engine switch
    {
        null or "" => "none",
        "none" or "ai-unavailable" => "unavailable",
        "manual" => "manual",
        "rules" => "rules",
        _ when engine.StartsWith("manual+", StringComparison.Ordinal) => "manual",
        _ => "llm"          // gemini, azure_openai
    };

    public static AiHealthDto AiHealth(IReadOnlyList<TicketFact> facts, object? service)
    {
        var analysed = facts.Where(f => f.AiEngine is not null).ToList();
        var classifiedByAi = analysed.Where(f => EngineFamily(f.AiEngine) is "rules" or "llm").ToList();

        return new AiHealthDto(
            Analysed: analysed.Count,
            Engines: analysed.GroupBy(f => EngineFamily(f.AiEngine))
                .Select(g => new EngineShareDto(g.Key, g.Count()))
                .OrderByDescending(e => e.Count)
                .ToList(),
            AutoRoutePct: Pct(classifiedByAi.Count(f => f.AiConfidence >= ManualComplaintAnalyzer.AutoRouteThreshold), analysed.Count),
            AvgConfidence: classifiedByAi.Count == 0 ? null : Math.Round(classifiedByAi.Average(f => f.AiConfidence ?? 0), 3),
            TriageBacklog: facts.Count(f => f.Status == TicketStatus.Triage),
            SafetyOverrides: facts.Count(f => f.SafetyOverrideCode is not null),
            Service: service);
    }
}
