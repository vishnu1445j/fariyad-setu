using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Services;
using Hangfire;
using Hangfire.Dashboard;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Jobs;

/// <summary>
/// Runs every 15 minutes (CLAUDE.md section 4) and walks tickets up the escalation ladder.
/// All the logic is in <see cref="IEscalationService"/>; this class only exists so Hangfire
/// has something to schedule, and so the job is stored in PostgreSQL and survives a restart.
/// </summary>
public class EscalationJob
{
    public const string Id = "escalation-sweep";
    public const string Cron = "*/15 * * * *";

    private readonly IEscalationService _escalation;

    public EscalationJob(IEscalationService escalation) => _escalation = escalation;

    // If one sweep is still running when the next is due, skip rather than double-escalate.
    [DisableConcurrentExecution(timeoutInSeconds: 60)]
    [AutomaticRetry(Attempts = 0)]   // the next run in 15 minutes is the retry
    public Task RunAsync() => _escalation.SweepAsync();
}

/// <summary>
/// The 09:00 pendency digest: for each officer, how much is on their desk, how much is
/// overdue and how much falls due today; and the same rolled up for each TDO.
///
/// For now it writes to the log. Step 8 sends it as push + SMS using the daily_digest
/// template - the numbers computed here are exactly that template's placeholders.
/// </summary>
public class PendencyDigestJob
{
    public const string Id = "pendency-digest";
    public const string Cron = "0 9 * * *";

    private readonly AppDbContext _db;
    private readonly TimeProvider _time;
    private readonly ILogger<PendencyDigestJob> _log;

    public PendencyDigestJob(AppDbContext db, TimeProvider time, ILogger<PendencyDigestJob> log)
    {
        _db = db;
        _time = time;
        _log = log;
    }

    public record DigestLine(Guid OfficerId, string OfficerCode, string Role, int Pending, int Breached, int DueToday);

    [AutomaticRetry(Attempts = 1)]
    public async Task RunAsync()
    {
        var lines = await BuildAsync();

        _log.LogInformation("Pendency digest for {Date}: {Officers} officer(s) with open work",
            IndiaTime.DateOf(_time.GetUtcNow()), lines.Count);

        foreach (var line in lines)
        {
            _log.LogInformation(
                "DIGEST {Officer} ({Role}): pending {Pending}, overdue {Breached}, due today {DueToday}",
                line.OfficerCode, line.Role, line.Pending, line.Breached, line.DueToday);
        }
    }

    /// <summary>One line per officer with open tickets, plus one per TDO for their whole taluka. Worst first.</summary>
    public async Task<List<DigestLine>> BuildAsync(CancellationToken ct = default)
    {
        var now = _time.GetUtcNow();
        var today = IndiaTime.DateOf(now);

        var open = await _db.Tickets.AsNoTracking()
            .Where(t => t.Status != TicketStatus.Resolved && t.Status != TicketStatus.Closed)
            .Where(t => t.AssignedOfficerId != null)
            .Select(t => new { t.AssignedOfficerId, t.AssignedJurisdictionId, t.DueAt })
            .ToListAsync(ct);

        var officers = await _db.Officers.AsNoTracking()
            .Where(o => o.IsActive)
            .Select(o => new { o.Id, o.Code, o.Role, o.JurisdictionId })
            .ToListAsync(ct);

        var parents = await _db.Jurisdictions.AsNoTracking()
            .Select(j => new { j.Id, j.ParentId })
            .ToDictionaryAsync(j => j.Id, j => j.ParentId, ct);

        bool IsWithin(Guid? jurisdictionId, Guid ancestorId)
        {
            var current = jurisdictionId;
            var guard = 0;
            while (current is not null && guard++ < 10)
            {
                if (current == ancestorId) return true;
                current = parents.TryGetValue(current.Value, out var parent) ? parent : null;
            }
            return false;
        }

        var lines = new List<DigestLine>();

        foreach (var officer in officers)
        {
            // A TDO's digest covers the taluka; everyone else's covers their own desk.
            var mine = officer.Role == OfficerRole.Tdo
                ? open.Where(t => IsWithin(t.AssignedJurisdictionId, officer.JurisdictionId)).ToList()
                : open.Where(t => t.AssignedOfficerId == officer.Id).ToList();

            if (mine.Count == 0) continue;

            lines.Add(new DigestLine(
                officer.Id,
                officer.Code,
                officer.Role.ToString(),
                Pending: mine.Count,
                Breached: mine.Count(t => t.DueAt != null && t.DueAt < now),
                DueToday: mine.Count(t => t.DueAt != null && t.DueAt >= now && IndiaTime.DateOf(t.DueAt.Value) == today)));
        }

        return lines.OrderByDescending(l => l.Breached).ThenByDescending(l => l.Pending).ToList();
    }
}

/// <summary>
/// Rebuilds the dashboard's materialised view every 10 minutes (PROMPTS.md Step 6). The
/// dashboard also has a "refresh now" button, and the demo controls refresh after they act,
/// so a jury never waits ten minutes to see a change.
/// </summary>
public class DashboardRefreshJob
{
    public const string Id = "dashboard-refresh";
    public const string Cron = "*/10 * * * *";

    private readonly IDashboardService _dashboard;

    public DashboardRefreshJob(IDashboardService dashboard) => _dashboard = dashboard;

    [DisableConcurrentExecution(timeoutInSeconds: 120)]
    [AutomaticRetry(Attempts = 0)]
    public Task RunAsync() => _dashboard.RefreshAsync();
}

/// <summary>
/// Who may open /hangfire.
///
/// A signed-in Admin always can. A browser cannot attach a bearer token to a plain page
/// load, though, so in DEMO_MODE the dashboard is also open to the laptop itself (loopback
/// only) - which is how it is shown to a jury. With DEMO_MODE off, it is Admin or nothing.
/// </summary>
public class HangfireDashboardAuth : IDashboardAuthorizationFilter
{
    private readonly bool _demoMode;

    public HangfireDashboardAuth(bool demoMode) => _demoMode = demoMode;

    public bool Authorize(DashboardContext context)
    {
        var http = context.GetHttpContext();

        if (http.User.Identity?.IsAuthenticated == true && http.User.IsInRole(nameof(OfficerRole.Admin)))
        {
            return true;
        }

        if (!_demoMode) return false;

        var remote = http.Connection.RemoteIpAddress;
        return remote is not null && System.Net.IPAddress.IsLoopback(remote);
    }
}
