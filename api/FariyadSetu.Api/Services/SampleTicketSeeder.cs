using System.Text.Json;
using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace FariyadSetu.Api.Services;

/// <summary>A clock the sample seeder moves by hand, so history can be written in the past.</summary>
public class SimulatedClock : TimeProvider
{
    private DateTimeOffset _now;
    public SimulatedClock(DateTimeOffset now) => _now = now;
    public override DateTimeOffset GetUtcNow() => _now;
    public void Set(DateTimeOffset now) => _now = now;
}

/// <summary>An event bus that drops everything: 300 back-dated complaints must not ping live screens.</summary>
public class NullEventBus : ITicketEventBus
{
    public void Publish(TicketChanged change) { }
    public System.Threading.Channels.ChannelReader<TicketChanged> Subscribe(string subscriberName) =>
        System.Threading.Channels.Channel.CreateUnbounded<TicketChanged>().Reader;
}

public record SampleSeedResult(int Planned, int Created, int Duplicates, int Resolved, int Pending, int Failed, string Engine, double Seconds);

/// <summary>
/// Fills the dashboard with SAMPLE history: ~300 complaints over the last 60 days
/// (PROMPTS.md Step 6). Every one is invented - villages and officers are the sample masters,
/// the text is built from data/keywords.json, mobile numbers are random fakes.
///
/// Nothing is written directly. Each complaint goes through the real pipeline on a simulated
/// clock: it is filed at its past moment, analysed by the AI service, routed, checked for
/// duplicates, and then lives its life in time order - started, sometimes paused for the
/// citizen, escalated when its deadline passes, resolved on time or late, rated, sometimes
/// reopened. So every timeline, SLA stage and escalation is genuine output of the system.
///
/// Two deliberate shapes in the data:
///   - a water hotspot: two Gadhada villages, many no-water complaints in the last 12 days
///   - nothing left pending in the demo Gram Panchayat (Botad-1), so the live jury complaint
///     is not buried in the Talati's queue
/// </summary>
public class SampleTicketSeeder
{
    public const string DemoGramPanchayat = "GP-BOT-01";
    private static readonly string[] HotspotVillages = { "GP-GAD-02-V1", "GP-GAD-02-V2" };
    private const int HistoryDays = 60;

    private static readonly (string Taluka, double Weight)[] TalukaWeights =
        { ("T-BOTAD", 0.32), ("T-BARWALA", 0.22), ("T-GADHADA", 0.26), ("T-RANPUR", 0.20) };

    private static readonly (string Category, double Weight)[] CategoryWeights =
    {
        ("water", 0.25), ("roads", 0.12), ("sanitation", 0.15), ("electricity", 0.12), ("pension", 0.10),
        ("scheme", 0.10), ("health", 0.06), ("education", 0.05), ("other", 0.05)
    };

    private static readonly string[] Openings = { "", "સાહેબ, ", "અમારા ગામમાં ", "અમારી શેરીમાં ", "ફળિયામાં ", "નમસ્તે, " };
    private static readonly string[] Endings = { "", " કૃપા કરીને જલદી કરો.", " ઘણી તકલીફ છે.", " વહેલી તકે ઉકેલ લાવો.", " ઘણા દિવસથી આમ છે." };
    private static readonly string[] Remarks =
    {
        "સ્થળ તપાસ કરી કામ પૂર્ણ કર્યું", "રિપેર કરાવી દીધું", "સંબંધિત ટીમને મોકલી કામ કરાવ્યું",
        "નવો સામાન નાખી ચાલુ કર્યું", "અરજદાર સાથે વાત કરી ઉકેલ લાવ્યા", "મંજૂરી મળી, લાભ જમા કર્યો"
    };

    private readonly AppDbContext _db;
    private readonly IAiClient _ai;
    private readonly IFieldProtector _protector;
    private readonly IDashboardService _dashboard;
    private readonly TimeProvider _realTime;
    private readonly IConfiguration _config;
    private readonly ILogger<SampleTicketSeeder> _log;

    public SampleTicketSeeder(AppDbContext db, IAiClient ai, IFieldProtector protector, IDashboardService dashboard,
        TimeProvider realTime, IConfiguration config, ILogger<SampleTicketSeeder> log)
    {
        _db = db;
        _ai = ai;
        _protector = protector;
        _dashboard = dashboard;
        _realTime = realTime;
        _config = config;
        _log = log;
    }

    private sealed record Plan(DateTimeOffset At, string VillageCode, string SubCode, bool Hotspot);

    private sealed class Life
    {
        public Guid TicketId;
        public bool OnTime;
        public bool Reopened;
    }

    public async Task<SampleSeedResult> SeedAsync(int count, CancellationToken ct = default)
    {
        var started = DateTimeOffset.UtcNow;
        var now = _realTime.GetUtcNow();
        var rng = new Random(20261113);
        var clock = new SimulatedClock(now);
        var bus = new NullEventBus();

        // ---- the real services, on the simulated clock and the silent bus
        var analyzer = await PickAnalyzerAsync(ct);
        var sla = new SlaClock(new WorkingDayCalculator(_db));
        var tickets = new TicketService(_db, new RoutingEngine(_db, NullLogger<RoutingEngine>.Instance),
            new TicketNumberGenerator(_db), sla, analyzer,
            new DuplicateDetector(_db, _ai, NullLogger<DuplicateDetector>.Instance),
            _protector, bus, NullLogger<TicketService>.Instance, clock);
        var escalation = new EscalationService(_db, sla, bus, clock, NullLogger<EscalationService>.Instance);

        // ---- masters
        var villages = await (from v in _db.Jurisdictions.AsNoTracking().Where(j => j.Level == JurisdictionLevel.Village)
                              join gp in _db.Jurisdictions.AsNoTracking() on v.ParentId equals gp.Id
                              join t in _db.Jurisdictions.AsNoTracking() on gp.ParentId equals t.Id
                              select new { v.Code, Gp = gp.Code, Taluka = t.Code }).ToListAsync(ct);
        var subsByCategory = (await _db.SubCategories.AsNoTracking().Include(s => s.Category).ToListAsync(ct))
            .GroupBy(s => s.Category.Code).ToDictionary(g => g.Key, g => g.Select(s => s.Code).ToList());
        var operators = await _db.Officers.AsNoTracking().Where(o => o.Role == OfficerRole.Operator)
            .Include(o => o.Jurisdiction).ToListAsync(ct);
        var phrases = LoadPhrases();

        // ---- plan the complaints
        var plans = new List<Plan>();
        var hotspotCount = Math.Min(30, count / 10);
        for (var i = 0; i < count; i++)
        {
            if (i < hotspotCount)
            {
                var sub = rng.NextDouble() < 0.75 ? "water_no_supply" : "water_contaminated";
                plans.Add(new Plan(now - TimeSpan.FromHours(rng.NextDouble() * 12 * 24 + 0.5),
                    HotspotVillages[rng.Next(HotspotVillages.Length)], sub, true));
                continue;
            }

            var taluka = Weighted(rng, TalukaWeights);
            var pool = villages.Where(v => v.Taluka == taluka).ToList();
            var village = pool[rng.Next(pool.Count)];
            var category = Weighted(rng, CategoryWeights);
            var subCode = subsByCategory[category][rng.Next(subsByCategory[category].Count)];

            var at = OfficeHours(rng, now - TimeSpan.FromDays(rng.NextDouble() * HistoryDays));
            // The demo Gram Panchayat keeps only old, finished work - see the class comment.
            if (village.Gp == DemoGramPanchayat && at > now.AddDays(-20)) at = at.AddDays(-25);
            if (at > now.AddMinutes(-30)) at = now.AddMinutes(-30);
            plans.Add(new Plan(at, village.Code, subCode, false));
        }

        var demoGpVillages = villages.Where(v => v.Gp == DemoGramPanchayat).Select(v => v.Code).ToHashSet();

        // ---- run history in time order
        var queue = new PriorityQueue<Func<Task>, DateTimeOffset>();
        var created = 0; var failed = 0;

        void At(DateTimeOffset when, Func<Task> action)
        {
            if (when <= now) queue.Enqueue(action, when);   // the future has not happened yet
        }

        async Task ScheduleChecks(Ticket t)
        {
            foreach (var stage in new[] { SlaStage.Reminder50, SlaStage.Warning80, SlaStage.BreachedL1, SlaStage.BreachedL2 })
            {
                if (await sla.ThresholdAtAsync(t, stage, ct) is { } when)
                {
                    var id = t.Id;
                    At(when.AddMinutes(1), () => escalation.CheckTicketAsync(id, ct));
                }
            }
        }

        async Task PlanLife(Ticket t, Life life, DateTimeOffset from)
        {
            await ScheduleChecks(t);
            if (t.DueAt is not { } due) return;

            var window = due - (t.SlaStartedAt ?? from);
            var resolveAt = from + window * (life.OnTime ? 0.25 + rng.NextDouble() * 0.7 : 1.05 + rng.NextDouble() * 1.2);
            if (demoGpVillages.Contains(VillageOf(t)) && resolveAt > now.AddHours(-2)) resolveAt = now.AddHours(-2 - rng.NextDouble() * 24);
            if (resolveAt <= from) resolveAt = from.AddHours(2);

            if (t.Status == TicketStatus.Forwarded)
            {
                At(resolveAt, () => Resolve(t.Id, life));
                return;
            }

            var startAt = from + (resolveAt - from) * (0.1 + rng.NextDouble() * 0.3);
            At(startAt, () => Act(t.Id, "start", null, null));

            // About one in twelve: the officer needs something from the citizen first.
            if (rng.NextDouble() < 0.08)
            {
                var askAt = startAt + (resolveAt - startAt) * 0.3;
                var replyAt = askAt + TimeSpan.FromHours(6 + rng.NextDouble() * 60);
                At(askAt, () => Act(t.Id, "ask_info", "ફોટો અને ચોક્કસ જગ્યા જણાવો", null));
                At(replyAt, () => Act(t.Id, "citizen_replied", "રામજી મંદિર પાસે", null));
                resolveAt += replyAt - askAt;
            }
            At(resolveAt, () => Resolve(t.Id, life));
        }

        async Task Act(Guid id, string action, string? question, string? remark)
        {
            var t = await _db.Tickets.FirstAsync(x => x.Id == id, ct);
            var actor = await ActorFor(t);
            await tickets.ApplyActionAsync(id, actor, new TicketActionRequest(action, question, null, question, remark), ct);
        }

        async Task Resolve(Guid id, Life life)
        {
            await escalation.CheckTicketAsync(id, ct);        // anything that came due on the way
            var t = await _db.Tickets.FirstAsync(x => x.Id == id, ct);
            if (t.Status is TicketStatus.Assigned or TicketStatus.Reopened) await Act(id, "start", null, null);
            t = await _db.Tickets.FirstAsync(x => x.Id == id, ct);
            if (t.Status == TicketStatus.WaitingForCitizen) await Act(id, "citizen_replied", null, null);
            await Act(id, "resolve", null, Remarks[rng.Next(Remarks.Length)]);

            var resolvedAt = clock.GetUtcNow();
            if (rng.NextDouble() < 0.55)
            {
                var satisfied = rng.NextDouble() < (life.OnTime ? 0.88 : 0.6);
                At(resolvedAt + TimeSpan.FromHours(2 + rng.NextDouble() * 60), () => Feedback(id, life, satisfied));
            }
            if (rng.NextDouble() < 0.5)
            {
                At(resolvedAt + TimeSpan.FromDays(1 + rng.NextDouble() * 3), async () =>
                {
                    var x = await _db.Tickets.FirstAsync(y => y.Id == id, ct);
                    if (x.Status == TicketStatus.Resolved) await Act(id, "close", null, null);
                });
            }
        }

        async Task Feedback(Guid id, Life life, bool satisfied)
        {
            var t = await _db.Tickets.FirstAsync(x => x.Id == id, ct);
            if (t.Status is not (TicketStatus.Resolved or TicketStatus.Closed)) return;
            if (!satisfied && life.Reopened) satisfied = true;   // reopen at most once - keep the sample readable

            await tickets.AddFeedbackAsync(id, satisfied, null, satisfied ? null : "હજુ તકલીફ છે", ct);
            t = await _db.Tickets.FirstAsync(x => x.Id == id, ct);
            if (t.Status == TicketStatus.Assigned)   // the thumbs-down reopened it
            {
                life.Reopened = true;
                life.OnTime = rng.NextDouble() < 0.6;
                await PlanLife(t, life, clock.GetUtcNow());
            }
        }

        async Task<Officer> ActorFor(Ticket t)
        {
            if (t.AssignedOfficerId is { } oid) return await _db.Officers.FirstAsync(o => o.Id == oid, ct);
            return await _db.Officers.FirstAsync(o => o.Role == OfficerRole.Admin, ct);
        }

        string VillageOf(Ticket t) => villages.FirstOrDefault(v => _villageIds.TryGetValue(v.Code, out var vid) && vid == t.VillageId)?.Code ?? "";

        _villageIds = await _db.Jurisdictions.AsNoTracking().Where(j => j.Level == JurisdictionLevel.Village)
            .ToDictionaryAsync(j => j.Code, j => j.Id, ct);

        foreach (var p in plans.OrderBy(p => p.At))
        {
            var plan = p;
            At(plan.At, async () =>
            {
                var withHint = rng.NextDouble() < 0.3;
                var channel = withHint
                    ? new[] { TicketChannel.Paper, TicketChannel.Operator, TicketChannel.Swagat }[rng.Next(3)]
                    : new[] { TicketChannel.CitizenApp, TicketChannel.CitizenApp, TicketChannel.Phone }[rng.Next(3)];

                var t = await tickets.CreateAsync(new CreateTicketRequest(
                    Compose(rng, phrases, plan.SubCode, plan.Hotspot), FakeMobile(rng), null, plan.VillageCode, null,
                    withHint ? plan.SubCode : null, channel, channel == TicketChannel.Swagat ? $"SWG-{rng.Next(10000, 99999)}" : null), ct);
                created++;

                if (t.DuplicateOfId is not null) return;    // a copy has no life of its own

                var onTime = demoGpVillages.Contains(plan.VillageCode) || rng.NextDouble() < (plan.Hotspot ? 0.45 : 0.72);
                var life = new Life { TicketId = t.Id, OnTime = onTime };

                if (t.Status == TicketStatus.Triage)
                {
                    // The AI was not sure: an inward clerk of that taluka decides within hours.
                    At(clock.GetUtcNow() + TimeSpan.FromHours(1 + rng.NextDouble() * 7), async () =>
                    {
                        var op = operators.FirstOrDefault(o => o.Jurisdiction.Code == villages.First(v => v.Code == plan.VillageCode).Taluka)
                                 ?? operators.First();
                        var triaged = await tickets.TriageAsync(t.Id, plan.SubCode, op, ct);
                        await PlanLife(triaged, life, clock.GetUtcNow());
                    });
                    return;
                }
                await PlanLife(t, life, clock.GetUtcNow());
            });
        }

        while (queue.TryDequeue(out var action, out var when))
        {
            ct.ThrowIfCancellationRequested();
            clock.Set(when);
            try
            {
                await action();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failed++;
                _db.ChangeTracker.Clear();      // a failed save must not poison the next one
                _log.LogWarning("Sample seeding: one step failed at {When}: {Error}", when, ex.Message);
            }
        }

        // Bring every open ticket's escalation up to the real now.
        clock.Set(now);
        var open = await _db.Tickets.AsNoTracking()
            .Where(t => t.Status != TicketStatus.Resolved && t.Status != TicketStatus.Closed && t.DuplicateOfId == null)
            .Select(t => t.Id).ToListAsync(ct);
        foreach (var id in open)
        {
            try { await escalation.CheckTicketAsync(id, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException) { failed++; _db.ChangeTracker.Clear(); _log.LogWarning("{Error}", ex.Message); }
        }

        await _dashboard.RefreshAsync(ct);

        var total = await _db.Tickets.CountAsync(ct);
        var duplicates = await _db.Tickets.CountAsync(t => t.DuplicateOfId != null, ct);
        var resolved = await _db.Tickets.CountAsync(t => t.Status == TicketStatus.Resolved || t.Status == TicketStatus.Closed, ct);
        var result = new SampleSeedResult(count, created, duplicates, resolved, total - resolved - duplicates, failed,
            analyzer is AiComplaintAnalyzer ? "ai-service" : "manual (AI service down)",
            Math.Round((DateTimeOffset.UtcNow - started).TotalSeconds, 1));

        _log.LogWarning("SAMPLE data: {Created} complaints over {Days} days ({Dup} duplicates, {Resolved} disposed, {Pending} pending, {Failed} failed steps) in {Seconds}s",
            result.Created, HistoryDays, result.Duplicates, result.Resolved, result.Pending, result.Failed, result.Seconds);
        return result;
    }

    private Dictionary<string, Guid> _villageIds = new();

    /// <summary>The real AI service when it answers - so the AI-health widget shows real behaviour.</summary>
    private async Task<IComplaintAnalyzer> PickAnalyzerAsync(CancellationToken ct)
    {
        try
        {
            await _ai.HealthAsync(ct);
            return new AiComplaintAnalyzer(_ai, NullLogger<AiComplaintAnalyzer>.Instance);
        }
        catch (AiUnavailableException)
        {
            _log.LogWarning("Sample seeding without the AI service: every complaint gets its intended subject");
            return new HintOnlyAnalyzer();
        }
    }

    /// <summary>Without the AI service, the sample falls back to the intended subject for every complaint.</summary>
    private sealed class HintOnlyAnalyzer : IComplaintAnalyzer
    {
        public Task<ComplaintAnalysis> AnalyzeAsync(ComplaintAnalysisRequest r, CancellationToken ct = default) =>
            Task.FromResult(new ComplaintAnalysis(r.SubCategoryCodeHint, null, r.VillageCodeHint,
                r.SubCategoryCodeHint is null ? 0 : 1.0, "manual", "sample-data"));
    }

    private Dictionary<string, List<string>> LoadPhrases()
    {
        var path = Path.Combine(_config["DataDir"] ?? "data", "keywords.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.GetProperty("sub_categories").EnumerateObject()
            .ToDictionary(p => p.Name, p => p.Value.GetProperty("gu").EnumerateArray().Select(x => x.GetString()!).ToList());
    }

    /// <summary>A plausible complaint from the keyword phrases of its subject, with spoken padding around it.</summary>
    private static string Compose(Random rng, Dictionary<string, List<string>> phrases, string sub, bool hotspot)
    {
        var list = phrases.TryGetValue(sub, out var p) && p.Count > 0 ? p : new List<string> { "તકલીફ છે" };
        var core = list[rng.Next(list.Count)];
        var days = hotspot || rng.NextDouble() < 0.25 ? $" {new[] { "બે", "ત્રણ", "ચાર", "પાંચ" }[rng.Next(4)]} દિવસથી" : "";
        return $"{Openings[rng.Next(Openings.Length)]}{core}{days}.{Endings[rng.Next(Endings.Length)]}".Trim();
    }

    /// <summary>Random 10-digit numbers starting 7-9. Not anyone's - and never the demo number 9876543210.</summary>
    private static string FakeMobile(Random rng) =>
        $"{rng.Next(7, 10)}{rng.Next(100000000, 999999999):D9}" is var m && m == "9876543210" ? "9000000000" : m;

    private static T Weighted<T>(Random rng, (T Value, double Weight)[] items)
    {
        var roll = rng.NextDouble() * items.Sum(i => i.Weight);
        foreach (var (value, weight) in items)
        {
            roll -= weight;
            if (roll <= 0) return value;
        }
        return items[^1].Value;
    }

    /// <summary>Complaints arrive mostly on weekdays, between 08:00 and 19:00 in Botad.</summary>
    private static DateTimeOffset OfficeHours(Random rng, DateTimeOffset at)
    {
        var ist = IndiaTime.ToIst(at);
        var hour = 8 + rng.NextDouble() * 11;
        var day = ist.Date;
        if ((day.DayOfWeek == DayOfWeek.Sunday || day.DayOfWeek == DayOfWeek.Saturday) && rng.NextDouble() < 0.7)
            day = day.AddDays(day.DayOfWeek == DayOfWeek.Saturday ? -1 : 1);
        return new DateTimeOffset(day.AddHours(hour), IndiaTime.Offset).ToUniversalTime();
    }
}
