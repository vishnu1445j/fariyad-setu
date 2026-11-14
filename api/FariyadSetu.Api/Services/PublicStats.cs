using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace FariyadSetu.Api.Services;

/// <summary>
/// The public transparency numbers on the landing page (team build spec section 4).
/// AGGREGATES ONLY: no ticket numbers, names, mobiles, villages or complaint text - the
/// smallest unit shown is a taluka, a category or a week. "Recently resolved" items carry
/// only taluka, category and days taken.
/// </summary>
public record PublicStatsDto(
    int Total,
    int Resolved,
    int Pending,
    int NewToday,
    double? AvgResolutionDays,
    double? ResolvedWithinSlaPct,
    IReadOnlyList<PublicTalukaDto> Talukas,
    IReadOnlyList<PublicCategoryDto> Categories,
    IReadOnlyList<PublicWeekDto> Weeks,
    IReadOnlyList<PublicResolvedDto> RecentlyResolved,
    IReadOnlyList<PublicTalukaRankDto> TopTalukas,
    bool SampleData,
    DateTimeOffset AsOf);

public record PublicTalukaDto(string Code, string NameGu, string NameEn, int Resolved, int Pending);
public record PublicCategoryDto(string Code, string NameGu, string NameEn, int Count);
public record PublicWeekDto(DateOnly WeekStart, int Received, int Resolved);
public record PublicResolvedDto(string? TalukaNameGu, string? TalukaNameEn, string? CategoryCode, string? CategoryNameGu, string? CategoryNameEn, int Days);
public record PublicTalukaRankDto(string Code, string NameGu, string NameEn, double OnTimePct, int Resolved);

public static class PublicStatsCalculator
{
    public const int Weeks = 12;
    /// <summary>A taluka needs this many resolved complaints to appear in the leaderboard.</summary>
    public const int RankMinimum = 5;

    public static PublicStatsDto From(IReadOnlyList<TicketFact> facts, DateTimeOffset now, bool sampleData)
    {
        // A duplicate is one more voice on an existing complaint, not one more piece of work.
        var work = facts.Where(f => !f.IsDuplicate).ToList();
        var resolved = work.Where(f => f.IsDisposed && f.DisposedAt is not null).ToList();
        var today = IndiaTime.StartOfDayUtc(IndiaTime.DateOf(now));

        double? avgDays = resolved.Count == 0
            ? null
            : Math.Round(resolved.Average(f => (f.DisposedAt!.Value - f.CreatedAt).TotalDays), 1);
        var withDeadline = resolved.Where(f => f.DueAt is not null).ToList();
        double? withinPct = withDeadline.Count == 0
            ? null
            : Math.Round(100.0 * withDeadline.Count(f => f.DisposedAt <= f.DueAt) / withDeadline.Count, 1);

        var talukas = work.Where(f => f.TalukaCode is not null)
            .GroupBy(f => f.TalukaCode!)
            .Select(g => new PublicTalukaDto(g.Key, g.First().TalukaNameGu ?? g.Key, g.First().TalukaNameEn ?? g.Key,
                g.Count(f => f.IsDisposed), g.Count(f => !f.IsDisposed)))
            .OrderBy(t => t.NameEn).ToList();

        var categories = work.Where(f => f.CategoryCode is not null)
            .GroupBy(f => f.CategoryCode!)
            .Select(g => new PublicCategoryDto(g.Key, g.First().CategoryNameGu ?? g.Key, g.First().CategoryNameEn ?? g.Key, g.Count()))
            .OrderByDescending(c => c.Count).ToList();

        // Weeks start on Monday, India time; the last one is the current week.
        var thisWeek = MondayOf(IndiaTime.DateOf(now));
        var weeks = Enumerable.Range(0, Weeks).Select(i => thisWeek.AddDays(-7 * (Weeks - 1 - i))).ToList();
        var weekRows = weeks.Select(w => new PublicWeekDto(w,
            work.Count(f => MondayOf(IndiaTime.DateOf(f.CreatedAt)) == w),
            resolved.Count(f => MondayOf(IndiaTime.DateOf(f.DisposedAt!.Value)) == w))).ToList();

        var recent = resolved.OrderByDescending(f => f.DisposedAt).Take(5)
            .Select(f => new PublicResolvedDto(f.TalukaNameGu, f.TalukaNameEn, f.CategoryCode, f.CategoryNameGu, f.CategoryNameEn,
                Math.Max(0, (int)Math.Round((f.DisposedAt!.Value - f.CreatedAt).TotalDays))))
            .ToList();

        var ranks = withDeadline.Where(f => f.TalukaCode is not null)
            .GroupBy(f => f.TalukaCode!)
            .Where(g => g.Count() >= RankMinimum)
            .Select(g => new PublicTalukaRankDto(g.Key, g.First().TalukaNameGu ?? g.Key, g.First().TalukaNameEn ?? g.Key,
                Math.Round(100.0 * g.Count(f => f.DisposedAt <= f.DueAt) / g.Count(), 1), g.Count()))
            .OrderByDescending(r => r.OnTimePct).ThenByDescending(r => r.Resolved).ToList();

        return new PublicStatsDto(
            work.Count, resolved.Count, work.Count(f => !f.IsDisposed), work.Count(f => f.CreatedAt >= today),
            avgDays, withinPct, talukas, categories, weekRows, recent, ranks, sampleData, now);
    }

    private static DateOnly MondayOf(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));
}

public interface IPublicStatsService
{
    Task<PublicStatsDto> GetAsync(CancellationToken ct = default);
}

/// <summary>Reads the dashboard's materialised view (mv_ticket_facts) and caches the answer for 5 minutes.</summary>
public class PublicStatsService : IPublicStatsService
{
    public static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(5);
    private const string CacheKey = "public-stats";

    private readonly AppDbContext _db;
    private readonly IMemoryCache _cache;
    private readonly TimeProvider _time;

    public PublicStatsService(AppDbContext db, IMemoryCache cache, TimeProvider time)
    {
        _db = db;
        _cache = cache;
        _time = time;
    }

    public async Task<PublicStatsDto> GetAsync(CancellationToken ct = default)
    {
        if (_cache.TryGetValue(CacheKey, out PublicStatsDto? cached) && cached is not null) return cached;

        var facts = await _db.TicketFacts.AsNoTracking().ToListAsync(ct);
        // Every village is still a sample one until the LGD list arrives (CLAUDE.md section 4).
        var sample = await _db.Jurisdictions.AnyAsync(j => j.Level == JurisdictionLevel.Village && j.IsSample, ct);
        var stats = PublicStatsCalculator.From(facts, _time.GetUtcNow(), sample);

        _cache.Set(CacheKey, stats, CacheFor);
        return stats;
    }
}
