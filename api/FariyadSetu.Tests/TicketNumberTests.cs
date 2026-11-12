using FariyadSetu.Api.Services;

namespace FariyadSetu.Tests;

/// <summary>Ticket numbers are BTD-YY-NNNNN (CLAUDE.md section 4) - citizens read these out loud.</summary>
public class TicketNumberTests
{
    [Theory]
    [InlineData(2026, 412, "BTD-26-00412")]
    [InlineData(2026, 1, "BTD-26-00001")]
    [InlineData(2026, 99999, "BTD-26-99999")]
    [InlineData(2027, 7, "BTD-27-00007")]
    [InlineData(2100, 12, "BTD-00-00012")]
    public void Formats_as_BTD_YY_NNNNN(int year, int sequence, string expected)
    {
        Assert.Equal(expected, TicketNumber.Format(year, sequence));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(100000)]
    public void Refuses_a_sequence_that_does_not_fit(int sequence)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TicketNumber.Format(2026, sequence));
    }

    [Theory]
    [InlineData("BTD-26-00412", true)]
    [InlineData("BTD-00-00001", true)]
    [InlineData("btd-26-00412", false)]     // the number is printed and spoken in capitals
    [InlineData("BTD-26-412", false)]       // must be padded to 5 digits
    [InlineData("BTD-2026-00412", false)]
    [InlineData("ABC-26-00412", false)]
    [InlineData("BTD-26-00412 ", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Validates_strictly(string? candidate, bool expected)
    {
        Assert.Equal(expected, TicketNumber.IsValid(candidate));
    }

    [Fact]
    public void Round_trips_through_TryParse()
    {
        Assert.True(TicketNumber.TryParse("BTD-26-00412", out var year, out var sequence));
        Assert.Equal(2026, year);
        Assert.Equal(412, sequence);
        Assert.Equal("BTD-26-00412", TicketNumber.Format(year, sequence));
    }

    [Fact]
    public void TryParse_rejects_rubbish_without_throwing()
    {
        Assert.False(TicketNumber.TryParse("not-a-ticket", out _, out _));
        Assert.False(TicketNumber.TryParse(null, out _, out _));
    }

    [Fact]
    public async Task Numbers_are_sequential_within_a_year_and_restart_the_next_year()
    {
        using var world = new TestWorld();
        var generator = new TicketNumberGenerator(world.Db);

        var first = await generator.NextAsync(new DateTimeOffset(2026, 1, 5, 0, 0, 0, TimeSpan.Zero));
        var second = await generator.NextAsync(new DateTimeOffset(2026, 6, 5, 0, 0, 0, TimeSpan.Zero));
        var nextYear = await generator.NextAsync(new DateTimeOffset(2027, 1, 2, 0, 0, 0, TimeSpan.Zero));

        Assert.Equal("BTD-26-00001", first);
        Assert.Equal("BTD-26-00002", second);
        Assert.Equal("BTD-27-00001", nextYear);
    }

    [Fact]
    public async Task Never_issues_the_same_number_twice()
    {
        using var world = new TestWorld();
        var generator = new TicketNumberGenerator(world.Db);
        var now = new DateTimeOffset(2026, 4, 1, 0, 0, 0, TimeSpan.Zero);

        var issued = new List<string>();
        for (var i = 0; i < 50; i++)
        {
            issued.Add(await generator.NextAsync(now));
        }

        Assert.Equal(50, issued.Distinct().Count());
        Assert.All(issued, n => Assert.True(TicketNumber.IsValid(n), $"{n} is not a valid ticket number"));
    }
}
