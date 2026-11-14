using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Dtos;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Services;

/// <summary>What the dashboard was asked for, after the officer's scope has been applied.</summary>
public record DashboardQuery(DateOnly From, DateOnly To, string? Taluka, string? Branch, string? Category, bool ScopedToOwnTaluka);

public interface IDashboardService
{
    /// <summary>Applies the officer's scope: the DDO and admin see the district, a TDO their own taluka.</summary>
    Task<DashboardQuery> ScopeAsync(Officer officer, DateOnly? from, DateOnly? to,
        string? taluka, string? branch, string? category, int defaultDays, CancellationToken ct = default);

    Task<(IReadOnlyList<TicketFact> Facts, DateTimeOffset? AsOf)> LoadAsync(DashboardQuery q, CancellationToken ct = default);
    Task<DashboardDto> BuildAsync(DashboardQuery q, CancellationToken ct = default);
    Task<DashboardOptionsDto> OptionsAsync(CancellationToken ct = default);

    /// <summary>Rebuilds mv_ticket_facts. Returns false where there is no view (the in-memory test database).</summary>
    Task<bool> RefreshAsync(CancellationToken ct = default);
}

/// <summary>
/// Reads the dashboard's materialised view, filtered in SQL, and hands the rows to
/// <see cref="DashboardCalculator"/>. The view does the heavy joins; the few thousand rows a
/// district produces in a period are cheap to aggregate in memory, and doing it in C# means
/// the exact code the tests check is the code the DDO sees.
/// </summary>
public class DashboardService : IDashboardService
{
    private readonly AppDbContext _db;
    private readonly IAiClient? _ai;
    private readonly TimeProvider _time;
    private readonly ILogger<DashboardService> _log;

    public DashboardService(AppDbContext db, TimeProvider time, ILogger<DashboardService> log, IAiClient? ai = null)
    {
        _db = db;
        _time = time;
        _log = log;
        _ai = ai;
    }

    public async Task<DashboardQuery> ScopeAsync(Officer officer, DateOnly? from, DateOnly? to,
        string? taluka, string? branch, string? category, int defaultDays, CancellationToken ct = default)
    {
        var today = IndiaTime.DateOf(_time.GetUtcNow());
        var end = to ?? today;
        var start = from ?? end.AddDays(-(defaultDays - 1));
        if (start > end) (start, end) = (end, start);

        var scoped = false;
        if (officer.Role == OfficerRole.Tdo)
        {
            // A TDO's dashboard is their taluka, whatever the query string says.
            var own = await _db.Jurisdictions.AsNoTracking()
                .Where(j => j.Id == officer.JurisdictionId)
                .Select(j => j.Code)
                .FirstAsync(ct);
            taluka = own;
            scoped = true;
        }

        return new DashboardQuery(start, end, Blank(taluka), Blank(branch), Blank(category), scoped);
    }

    public async Task<(IReadOnlyList<TicketFact> Facts, DateTimeOffset? AsOf)> LoadAsync(DashboardQuery q, CancellationToken ct = default)
    {
        // The period is in Indian calendar days, inclusive at both ends.
        var fromUtc = new DateTimeOffset(q.From.ToDateTime(TimeOnly.MinValue), IndiaTime.Offset).ToUniversalTime();
        var toUtc = new DateTimeOffset(q.To.AddDays(1).ToDateTime(TimeOnly.MinValue), IndiaTime.Offset).ToUniversalTime();

        var query = _db.TicketFacts.AsNoTracking()
            .Where(f => f.CreatedAt >= fromUtc && f.CreatedAt < toUtc);
        if (q.Taluka is not null) query = query.Where(f => f.TalukaCode == q.Taluka);
        if (q.Branch is not null) query = query.Where(f => f.BranchCode == q.Branch);
        if (q.Category is not null) query = query.Where(f => f.CategoryCode == q.Category);

        var facts = await query.ToListAsync(ct);

        // "Data as of" must be known even for an empty period.
        DateTimeOffset? asOf = facts.Count > 0
            ? facts[0].RefreshedAt
            : await _db.TicketFacts.AsNoTracking().Select(f => (DateTimeOffset?)f.RefreshedAt).FirstOrDefaultAsync(ct);

        return (facts, asOf);
    }

    public async Task<DashboardDto> BuildAsync(DashboardQuery q, CancellationToken ct = default)
    {
        var (facts, asOf) = await LoadAsync(q, ct);
        var now = _time.GetUtcNow();
        var options = await OptionsAsync(ct);

        object? service = null;
        if (_ai is not null)
        {
            try { service = await _ai.HealthAsync(ct); }
            catch (AiUnavailableException) { service = new { status = "down" }; }
        }

        var talukas = q.Taluka is null ? options.Talukas : options.Talukas.Where(t => t.Code == q.Taluka).ToList();
        var categories = q.Category is null ? options.Categories : options.Categories.Where(c => c.Code == q.Category).ToList();

        return new DashboardDto(
            new DashboardFilterDto(q.From, q.To, q.Taluka, q.Branch, q.Category, q.ScopedToOwnTaluka),
            asOf,
            DashboardCalculator.Kpis(facts, now),
            DashboardCalculator.Ageing(facts, now),
            DashboardCalculator.Matrix(facts, now, talukas, categories),
            DashboardCalculator.Heatmap(facts, now),
            DashboardCalculator.PendencyByOfficer(facts, now),
            DashboardCalculator.PendencyByBranch(facts, now),
            DashboardCalculator.Hotspots(facts),
            DashboardCalculator.AiHealth(facts, service));
    }

    public async Task<DashboardOptionsDto> OptionsAsync(CancellationToken ct = default)
    {
        var talukas = await _db.Jurisdictions.AsNoTracking()
            .Where(j => j.Level == JurisdictionLevel.Taluka)
            .OrderBy(j => j.Code)
            .Select(j => new MatrixAxisDto(j.Code, j.NameGu, j.NameEn))
            .ToListAsync(ct);
        var branches = await _db.Branches.AsNoTracking()
            .OrderBy(b => b.NameEn)
            .Select(b => new MatrixAxisDto(b.Code, b.NameGu, b.NameEn))
            .ToListAsync(ct);
        var categories = await _db.Categories.AsNoTracking()
            .OrderBy(c => c.SortOrder)
            .Select(c => new MatrixAxisDto(c.Code, c.NameGu, c.NameEn))
            .ToListAsync(ct);
        return new DashboardOptionsDto(talukas, branches, categories);
    }

    public async Task<bool> RefreshAsync(CancellationToken ct = default)
    {
        if (!_db.Database.IsRelational()) return false;

        // CONCURRENTLY: readers keep the old snapshot until the new one is ready. It needs the
        // unique index the migration creates, and a view that has been populated once.
        await _db.Database.ExecuteSqlRawAsync(
            $"REFRESH MATERIALIZED VIEW CONCURRENTLY {AppDbContext.TicketFactsView}", ct);
        _log.LogInformation("Dashboard view refreshed");
        return true;
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
