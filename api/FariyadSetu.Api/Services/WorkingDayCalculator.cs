using FariyadSetu.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Services;

/// <summary>
/// Turns "SLA 2 days" into a real deadline, counting working days only.
///
/// Weekends are Saturday and Sunday. Whether Panchayat offices actually work on the 1st,
/// 3rd and 5th Saturday is open question 4.3 in docs/open-questions.md - when that is
/// answered, change WorkingDayCalculator.IsWeekend and nothing else.
///
/// Step 3 adds the rest of the clock: pausing in WaitingForCitizen and resuming on reply.
/// </summary>
public interface IWorkingDayCalculator
{
    Task<DateTimeOffset> AddWorkingDaysAsync(DateTimeOffset from, int days, CancellationToken ct = default);
    Task<int> CountWorkingDaysAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default);
    Task<bool> IsWorkingDayAsync(DateOnly date, CancellationToken ct = default);
}

public class WorkingDayCalculator : IWorkingDayCalculator
{
    private readonly AppDbContext _db;

    /// <summary>Holidays change about once a year, so one database read per process is plenty.</summary>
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

    /// <summary>
    /// Counts <paramref name="days"/> working days forward. The deadline lands at the end of
    /// that working day (23:59:59 local), which is what an officer means by "within 2 days".
    /// </summary>
    public async Task<DateTimeOffset> AddWorkingDaysAsync(DateTimeOffset from, int days, CancellationToken ct = default)
    {
        if (days < 0) throw new ArgumentOutOfRangeException(nameof(days), "SLA days cannot be negative.");

        var holidays = await LoadHolidaysAsync(ct);
        var date = DateOnly.FromDateTime(from.Date);
        var remaining = days;

        while (remaining > 0)
        {
            date = date.AddDays(1);
            if (!IsWeekend(date) && !holidays.Contains(date)) remaining--;
        }

        // Same offset as the starting instant, so the demo laptop and the server agree.
        return new DateTimeOffset(date.ToDateTime(new TimeOnly(23, 59, 59)), from.Offset);
    }

    /// <summary>Working days strictly after <paramref name="from"/> up to and including <paramref name="to"/>.</summary>
    public async Task<int> CountWorkingDaysAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default)
    {
        if (to <= from) return 0;

        var holidays = await LoadHolidaysAsync(ct);
        var date = DateOnly.FromDateTime(from.Date);
        var end = DateOnly.FromDateTime(to.Date);
        var count = 0;

        while (date < end)
        {
            date = date.AddDays(1);
            if (!IsWeekend(date) && !holidays.Contains(date)) count++;
        }
        return count;
    }

    private async Task<HashSet<DateOnly>> LoadHolidaysAsync(CancellationToken ct)
    {
        return _holidays ??= (await _db.Holidays
            .AsNoTracking()
            .Select(h => h.Date)
            .ToListAsync(ct)).ToHashSet();
    }
}
