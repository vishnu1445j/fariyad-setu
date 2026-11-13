using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Services;

namespace FariyadSetu.Tests;

/// <summary>
/// Deadlines are counted in working days on the Indian calendar. Getting this wrong moves
/// every SLA in the system, so weekends, holidays and the midnight boundary are pinned here.
/// </summary>
public class WorkingDayCalculatorTests
{
    // 2026-03-02 is a Monday. 2026-03-05 (Thursday) is seeded as a holiday in TestWorld.
    // 10:00 UTC is 15:30 in India - comfortably the same calendar day in both.
    private static readonly DateTimeOffset Monday = new(2026, 3, 2, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Two_working_days_from_a_Monday_is_Wednesday()
    {
        using var world = new TestWorld();

        var due = await world.WorkingDays().AddWorkingDaysAsync(Monday, 2);

        Assert.Equal(new DateOnly(2026, 3, 4), IndiaTime.DateOf(due));
        Assert.Equal(DayOfWeek.Wednesday, IndiaTime.ToIst(due).DayOfWeek);
    }

    [Fact]
    public async Task A_deadline_lands_at_the_end_of_the_working_day_in_India()
    {
        using var world = new TestWorld();

        var due = await world.WorkingDays().AddWorkingDaysAsync(Monday, 1);
        var local = IndiaTime.ToIst(due);

        Assert.Equal(23, local.Hour);
        Assert.Equal(59, local.Minute);
    }

    [Fact]
    public async Task Deadlines_are_returned_in_UTC_because_that_is_all_PostgreSQL_will_store()
    {
        using var world = new TestWorld();

        var due = await world.WorkingDays().AddWorkingDaysAsync(Monday, 1);

        Assert.Equal(TimeSpan.Zero, due.Offset);
    }

    [Fact]
    public async Task Weekends_do_not_count()
    {
        using var world = new TestWorld();

        // Friday 2026-03-06 + 1 working day must be Monday 2026-03-09, not Saturday.
        var friday = new DateTimeOffset(2026, 3, 6, 10, 0, 0, TimeSpan.Zero);
        var due = await world.WorkingDays().AddWorkingDaysAsync(friday, 1);

        Assert.Equal(DayOfWeek.Monday, IndiaTime.ToIst(due).DayOfWeek);
        Assert.Equal(new DateOnly(2026, 3, 9), IndiaTime.DateOf(due));
    }

    [Fact]
    public async Task Holidays_do_not_count_either()
    {
        using var world = new TestWorld();

        // Wednesday + 1 would be Thursday 2026-03-05, which is a holiday, so it is Friday.
        var wednesday = new DateTimeOffset(2026, 3, 4, 10, 0, 0, TimeSpan.Zero);
        var due = await world.WorkingDays().AddWorkingDaysAsync(wednesday, 1);

        Assert.Equal(new DateOnly(2026, 3, 6), IndiaTime.DateOf(due));
    }

    [Fact]
    public async Task A_holiday_next_to_a_weekend_makes_a_long_gap()
    {
        using var world = new TestWorld();
        world.Db.Holidays.Add(new Holiday { Date = new DateOnly(2026, 3, 6), NameGu = "રજા", NameEn = "Friday holiday" });
        await world.Db.SaveChangesAsync();

        // Wednesday + 1: Thursday holiday, Friday holiday, Saturday, Sunday -> Monday.
        var wednesday = new DateTimeOffset(2026, 3, 4, 10, 0, 0, TimeSpan.Zero);
        var due = await world.WorkingDays().AddWorkingDaysAsync(wednesday, 1);

        Assert.Equal(new DateOnly(2026, 3, 9), IndiaTime.DateOf(due));
    }

    [Fact]
    public async Task A_long_SLA_skips_every_weekend_and_holiday_on_the_way()
    {
        using var world = new TestWorld();

        // 15 working days from Monday 2026-03-02, with one holiday on the 5th:
        // 3,4,(5 holiday),6, 9,10,11,12,13, 16,17,18,19,20, 23,24.
        var due = await world.WorkingDays().AddWorkingDaysAsync(Monday, 15);

        Assert.Equal(new DateOnly(2026, 3, 24), IndiaTime.DateOf(due));
    }

    [Fact]
    public async Task The_day_is_the_Indian_day_not_the_UTC_day()
    {
        using var world = new TestWorld();

        // 20:00 UTC on Sunday is already 01:30 on Monday in Botad. Counting from the UTC date
        // would call this a Sunday complaint and give the officer a day less than the citizen sees.
        var lateSundayUtc = new DateTimeOffset(2026, 3, 1, 20, 0, 0, TimeSpan.Zero);
        Assert.Equal(new DateOnly(2026, 3, 2), IndiaTime.DateOf(lateSundayUtc));

        var due = await world.WorkingDays().AddWorkingDaysAsync(lateSundayUtc, 2);

        Assert.Equal(new DateOnly(2026, 3, 4), IndiaTime.DateOf(due));   // Monday + 2 = Wednesday
    }

    [Fact]
    public async Task Zero_days_means_the_same_day()
    {
        using var world = new TestWorld();

        var due = await world.WorkingDays().AddWorkingDaysAsync(Monday, 0);

        Assert.Equal(new DateOnly(2026, 3, 2), IndiaTime.DateOf(due));
    }

    [Fact]
    public async Task A_negative_SLA_is_a_mistake_worth_shouting_about()
    {
        using var world = new TestWorld();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => world.WorkingDays().AddWorkingDaysAsync(Monday, -1));
    }

    [Fact]
    public async Task Knows_a_working_day_from_a_weekend_and_a_holiday()
    {
        using var world = new TestWorld();
        var calculator = world.WorkingDays();

        Assert.True(await calculator.IsWorkingDayAsync(new DateOnly(2026, 3, 2)));    // Monday
        Assert.False(await calculator.IsWorkingDayAsync(new DateOnly(2026, 3, 7)));   // Saturday
        Assert.False(await calculator.IsWorkingDayAsync(new DateOnly(2026, 3, 8)));   // Sunday
        Assert.False(await calculator.IsWorkingDayAsync(new DateOnly(2026, 3, 5)));   // holiday
    }

    [Fact]
    public async Task Counts_the_working_days_between_two_dates()
    {
        using var world = new TestWorld();

        // Monday 2026-03-02 to Monday 2026-03-09: Tue, Wed, Fri (Thu is a holiday), Mon = 4.
        var days = await world.WorkingDays().CountWorkingDaysAsync(
            Monday, new DateTimeOffset(2026, 3, 9, 10, 0, 0, TimeSpan.Zero));

        Assert.Equal(4, days);
    }

    [Theory]
    [InlineData(2026, 3, 4, 2026, 3, 4)]    // Wednesday stays Wednesday
    [InlineData(2026, 3, 5, 2026, 3, 6)]    // holiday Thursday rolls to Friday
    [InlineData(2026, 3, 7, 2026, 3, 9)]    // Saturday rolls to Monday
    [InlineData(2026, 3, 8, 2026, 3, 9)]    // Sunday rolls to Monday
    public async Task Rolls_a_date_forward_to_the_end_of_a_working_day(
        int y, int m, int d, int expectedY, int expectedM, int expectedD)
    {
        using var world = new TestWorld();
        var instant = new DateTimeOffset(y, m, d, 6, 0, 0, TimeSpan.Zero);

        var rolled = await world.WorkingDays().EndOfWorkingDayOnOrAfterAsync(instant);

        Assert.Equal(new DateOnly(expectedY, expectedM, expectedD), IndiaTime.DateOf(rolled));
        Assert.Equal(23, IndiaTime.ToIst(rolled).Hour);
    }

    [Fact]
    public async Task The_due_date_on_a_real_ticket_uses_the_SLA_from_its_routing_rule()
    {
        using var world = new TestWorld(Monday);

        var ticket = await world.FileWaterComplaintAsync();

        Assert.Equal(2, ticket.SlaDays);
        Assert.Equal(new DateOnly(2026, 3, 4), IndiaTime.DateOf(ticket.DueAt!.Value));
    }
}
