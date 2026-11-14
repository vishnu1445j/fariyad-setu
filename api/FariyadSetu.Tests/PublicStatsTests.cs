using System.Text.Json;
using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Services;

namespace FariyadSetu.Tests;

/// <summary>The landing page's public numbers: right sums, and never a personal detail.</summary>
public class PublicStatsTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 6, 30, 0, TimeSpan.Zero);   // Saturday noon IST

    private static TicketFact Fact(double createdDaysAgo, double? resolvedDaysAgo = null, double? dueAfterDays = 3,
        string taluka = "T-BOT", string category = "water", bool duplicate = false)
    {
        var created = Now.AddDays(-createdDaysAgo);
        DateTimeOffset? disposed = resolvedDaysAgo is null ? null : Now.AddDays(-resolvedDaysAgo.Value);
        return new TicketFact
        {
            TicketId = Guid.NewGuid(), TicketNo = "BTD-26-00001", CreatedAt = created,
            Status = disposed is null ? TicketStatus.Assigned : TicketStatus.Resolved,
            DueAt = dueAfterDays is null ? null : created.AddDays(dueAfterDays.Value),
            DisposedAt = disposed, IsDisposed = disposed is not null, IsDuplicate = duplicate,
            TalukaCode = taluka, TalukaNameGu = "બોટાદ", TalukaNameEn = "Botad",
            CategoryCode = category, CategoryNameGu = "પાણી", CategoryNameEn = "Water",
            VillageCode = "SECRET-VILLAGE", VillageNameGu = "ગુપ્ત ગામ", OfficerCode = "SECRET-OFFICER", OfficerNameGu = "ગુપ્ત અધિકારી",
        };
    }

    [Fact]
    public void Counts_add_up_and_duplicates_are_not_counted_twice()
    {
        var facts = new[]
        {
            Fact(10, resolvedDaysAgo: 8),                       // resolved in 2 days, on time (due after 3)
            Fact(10, resolvedDaysAgo: 2),                       // resolved in 8 days, late
            Fact(1),                                            // pending
            Fact(0.1),                                          // pending, filed today
            Fact(0.1, duplicate: true),                         // a second voice on an existing complaint
        };

        var s = PublicStatsCalculator.From(facts, Now, sampleData: true);

        Assert.Equal(4, s.Total);
        Assert.Equal(2, s.Resolved);
        Assert.Equal(2, s.Pending);
        Assert.Equal(1, s.NewToday);
        Assert.Equal(5.0, s.AvgResolutionDays);
        Assert.Equal(50.0, s.ResolvedWithinSlaPct);
        Assert.True(s.SampleData);
        Assert.Equal(12, s.Weeks.Count);
        Assert.Equal(4, s.Weeks.Sum(w => w.Received));
    }

    [Fact]
    public void Talukas_need_five_resolved_complaints_to_be_ranked()
    {
        var facts = Enumerable.Range(0, 5).Select(_ => Fact(10, resolvedDaysAgo: 9, taluka: "T-A"))
            .Concat(Enumerable.Range(0, 4).Select(_ => Fact(10, resolvedDaysAgo: 9, taluka: "T-B")))
            .ToList();

        var s = PublicStatsCalculator.From(facts, Now, false);

        var only = Assert.Single(s.TopTalukas);
        Assert.Equal("T-A", only.Code);
        Assert.Equal(100.0, only.OnTimePct);
    }

    [Fact]
    public void Nothing_personal_leaves_the_public_endpoint()
    {
        var s = PublicStatsCalculator.From(new[] { Fact(5, resolvedDaysAgo: 4), Fact(1) }, Now, false);
        var json = JsonSerializer.Serialize(s);

        Assert.DoesNotContain("SECRET", json);
        Assert.DoesNotContain("ગુપ્ત", json);
        Assert.DoesNotContain("BTD-26", json);       // no ticket numbers either
    }

    [Fact]
    public void An_empty_district_gives_zeros_not_errors()
    {
        var s = PublicStatsCalculator.From(Array.Empty<TicketFact>(), Now, true);
        Assert.Equal(0, s.Total);
        Assert.Null(s.AvgResolutionDays);
        Assert.Null(s.ResolvedWithinSlaPct);
        Assert.Empty(s.RecentlyResolved);
    }
}
