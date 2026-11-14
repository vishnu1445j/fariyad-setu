using FariyadSetu.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Services;

/// <summary>
/// Indian Standard Time helpers. India has one time zone and no daylight saving, so a fixed
/// +05:30 offset is exact - and it avoids time-zone database differences between Windows
/// (the demo laptop) and Linux (a later server).
///
/// Everything is STORED in UTC (PostgreSQL timestamptz, and Npgsql refuses anything else).
/// These helpers are for the moments where the calendar day matters: "which day is this
/// deadline on?" must be answered in Botad, not in Greenwich.
/// </summary>
public static class IndiaTime
{
    public static readonly TimeSpan Offset = new(5, 30, 0);

    public static DateTimeOffset ToIst(DateTimeOffset instant) => instant.ToOffset(Offset);

    /// <summary>The calendar date in India at this instant.</summary>
    public static DateOnly DateOf(DateTimeOffset instant) => DateOnly.FromDateTime(ToIst(instant).DateTime);

    /// <summary>23:59:59 IST on the given date, as a UTC instant ready to store.</summary>
    public static DateTimeOffset EndOfDayUtc(DateOnly date) =>
        new DateTimeOffset(date.ToDateTime(new TimeOnly(23, 59, 59)), Offset).ToUniversalTime();

    /// <summary>00:00 IST on the given date, as a UTC instant.</summary>
    public static DateTimeOffset StartOfDayUtc(DateOnly date) =>
        new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), Offset).ToUniversalTime();
}

/// <summary>
/// Turns "SLA 2 days" into a real deadline, counting working days only, on the Indian calendar.
///
/// Weekends are Saturday and Sunday. Whether Panchayat offices actually work on the 1st,
/// 3rd and 5th Saturday is open question 4.3 in docs/open-questions.md - when that is
/// answered, change WorkingDayCalculator.IsWeekend and nothing else.
/// </summary>
public interface IWorkingDayCalculator
{
    /// <summary>The end (23:59:59 IST) of the Nth working day after <paramref name="from"/>, in UTC.</summary>
    Task<DateTimeOffset> AddWorkingDaysAsync(DateTimeOffset from, int days, CancellationToken ct = default);

    Task<int> CountWorkingDaysAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default);
    Task<bool> IsWorkingDayAsync(DateOnly date, CancellationToken ct = default);

    /// <summary>
    /// If the instant falls on a weekend or holiday, moves it to the end of the next working
    /// day; otherwise to the end of its own day. Used when a paused clock resumes.
    /// </summary>
    Task<DateTimeOffset> EndOfWorkingDayOnOrAfterAsync(DateTimeOffset instant, CancellationToken ct = default);
}

public class WorkingDayCalculator : IWorkingDayCalculator
{
    private readonly AppDbContext _db;

    /// <summary>Holidays change about once a year, so one database read per request scope is plenty.</summary>
    private HashSet<DateOnly>? _holidays;

    public WorkingDayCalculator(AppDbContext db) => _db = db;

    public static bool IsWeekend(DateOnly date) =>
        date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    public async Task<bool> IsWorkingDayAsync(DateOnly date, CancellationToken ct = default)
    {
        if (IsWeekend(date)) return false;
        var holidays = await LoadHolidaysAsync(ct);
        return !holidays.Contains(date);
    }

    public async Task<DateTimeOffset> AddWorkingDaysAsync(DateTimeOffset from, int days, CancellationToken ct = default)
    {
        if (days < 0) throw new ArgumentOutOfRangeException(nameof(days), "SLA days cannot be negative.");

        var holidays = await LoadHolidaysAsync(ct);
        var date = IndiaTime.DateOf(from);
        var remaining = days;

        while (remaining > 0)
        {
            date = date.AddDays(1);
            if (!IsWeekend(date) && !holidays.Contains(date)) remaining--;
        }

        // The deadline is the end of that working day, which is what an officer means by
        // "within 2 days".
        return IndiaTime.EndOfDayUtc(date);
    }

    /// <summary>Working days strictly after <paramref name="from"/> up to and including <paramref name="to"/>.</summary>
    public async Task<int> CountWorkingDaysAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default)
    {
        if (to <= from) return 0;

        var holidays = await LoadHolidaysAsync(ct);
        var date = IndiaTime.DateOf(from);
        var end = IndiaTime.DateOf(to);
        var count = 0;

        while (date < end)
        {
            date = date.AddDays(1);
            if (!IsWeekend(date) && !holidays.Contains(date)) count++;
        }
        return count;
    }

    public async Task<DateTimeOffset> EndOfWorkingDayOnOrAfterAsync(DateTimeOffset instant, CancellationToken ct = default)
    {
        var holidays = await LoadHolidaysAsync(ct);
        var date = IndiaTime.DateOf(instant);

        var guard = 0;
        while ((IsWeekend(date) || holidays.Contains(date)) && guard++ < 60)
        {
            date = date.AddDays(1);
        }
        return IndiaTime.EndOfDayUtc(date);
    }

    private async Task<HashSet<DateOnly>> LoadHolidaysAsync(CancellationToken ct)
    {
        return _holidays ??= (await _db.Holidays
            .AsNoTracking()
            .Select(h => h.Date)
            .ToListAsync(ct)).ToHashSet();
    }
}
