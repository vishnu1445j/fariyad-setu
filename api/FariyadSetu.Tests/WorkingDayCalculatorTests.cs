using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Services;

namespace FariyadSetu.Tests;

/// <summary>
/// Deadlines are counted in working days. Getting this wrong moves every SLA in the system,
/// so weekends and holidays are pinned down here. The rest of the clock - pausing while we
/// wait for the citizen - arrives in Step 3.
/// </summary>
public class WorkingDayCalculatorTests
{
    // 2026-03-02 is a Monday. 2026-03-05 (Thursday) is seeded as a holiday in TestWorld.
    private static readonly DateTimeOffset Monday = new(2026, 3, 2, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Two_working_days_from_a_Monday_is_Wednesday()
    {
        using var world = new TestWorld();

        var due = await world.WorkingDays().AddWorkingDaysAsync(Monday, 2);

        Assert.Equal(new DateOnly(2026, 3, 4), DateOnly.FromDateTime(due.Date));
        Assert.Equal(DayOfWeek.Wednesday, due.DayOfWeek);
    }

    [Fact]
    public async Task A_deadline_lands_at_the_end_of_the_working_day()
    {
        using var world = new TestWorld();

        var due = await world.WorkingDays().AddWorkingDaysAsync(Monday, 1);

        Assert.Equal(23, due.Hour);
        Assert.Equal(59, due.Minute);
    }

    [Fact]
    public async Task Weekends_do_not_count()
    {
        using var world = new TestWorld();

        // Friday 2026-03-06 + 1 working day must be Monday 2026-03-09, not Saturday.
        var friday = new DateTimeOffset(2026, 3, 6, 10, 0, 0, TimeSpan.Zero);
        var due = await world.WorkingDays().AddWorkingDaysAsync(friday, 1);

        Assert.Equal(DayOfWeek.Monday, due.DayOfWeek);
        Assert.Equal(new DateOnly(2026, 3, 9), DateOnly.FromDateTime(due.Date));
    }

    [Fact]
    public async Task Holidays_do_not_count_either()
    {
        using var world = new TestWorld();

        // Wednesday + 1 would be Thursday 2026-03-05, which is a holiday, so it is Friday.
        var wednesday = new DateTimeOffset(2026, 3, 4, 10, 0, 0, TimeSpan.Zero);
        var due = await world.WorkingDays().AddWorkingDaysAsync(wednesday, 1);

        Assert.Equal(new DateOnly(2026, 3, 6), DateOnly.FromDateTime(due.Date));
    }

    [Fact]
    public async Task A_long_SLA_skips_every_weekend_and_holiday_on_the_way()
    {
        using var world = new TestWorld();

        // 15 working days from Monday 2026-03-02, with one holiday on the 5th:
        // 3,4,(5 holiday),6, 9,10,11,12,13, 16,17,18,19,20, 23,24 -> 16 calendar weekdays.
        var due = await world.WorkingDays().AddWorkingDaysAsync(Monday, 15);

        Assert.Equal(new DateOnly(2026, 3, 24), DateOnly.FromDateTime(due.Date));
    }

    [Fact]
    public async Task Zero_days_means_the_same_day()
    {
        using var world = new TestWorld();

        var due = await world.WorkingDays().AddWorkingDaysAsync(Monday, 0);

        Assert.Equal(new DateOnly(2026, 3, 2), DateOnly.FromDateTime(due.Date));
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

    [Fact]
    public async Task The_due_date_on_a_real_ticket_uses_the_SLA_from_its_routing_rule()
    {
        using var world = new TestWorld(Monday);

        var ticket = await world.Tickets().CreateAsync(new CreateTicketRequest(
            "પાણી નથી આવતું", "9876543210", null, world.Village.Code, null,
            world.WaterNoSupply.Code, TicketChannel.CitizenApp, null));

        Assert.Equal(2, ticket.SlaDays);
        Assert.Equal(new DateOnly(2026, 3, 4), DateOnly.FromDateTime(ticket.DueAt!.Value.Date));
    }
}
