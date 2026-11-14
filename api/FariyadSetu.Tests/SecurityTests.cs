using System.Text.RegularExpressions;
using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Services;

namespace FariyadSetu.Tests;

/// <summary>The Step 9 security pass, as checks that keep holding after it.</summary>
public partial class SecurityTests
{
    [Fact]
    public async Task One_number_may_file_five_complaints_a_day_and_no_more()
    {
        using var world = new TestWorld();

        for (var i = 0; i < TicketService.MaxComplaintsPerNumberPerDay; i++)
        {
            await world.FileWaterComplaintAsync("9876543210");
        }

        await Assert.ThrowsAsync<RateLimitedException>(() => world.FileWaterComplaintAsync("+91 98765 43210"));   // same number, other spelling
        await world.FileWaterComplaintAsync("9123456780");                                                      // someone else: fine
    }

    [Fact]
    public async Task The_limit_resets_on_the_next_Indian_calendar_day()
    {
        using var world = new TestWorld(new DateTimeOffset(2026, 3, 16, 18, 0, 0, TimeSpan.Zero));   // 23:30 IST
        for (var i = 0; i < TicketService.MaxComplaintsPerNumberPerDay; i++) await world.FileWaterComplaintAsync();

        world.Clock.Advance(TimeSpan.FromMinutes(31));                                                 // 00:01 IST next day
        var ticket = await world.FileWaterComplaintAsync();

        Assert.NotNull(ticket.TicketNo);
    }

    private static string RepoFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "infra"))) dir = dir.Parent;
        return Path.Combine(new[] { dir!.FullName }.Concat(parts).ToArray());
    }

    [Theory]
    [InlineData("api", "FariyadSetu.Api", "appsettings.json")]
    [InlineData("api", "FariyadSetu.Api", "appsettings.Development.json")]
    [InlineData("infra", ".env.example")]
    public void No_secret_is_written_in_a_committed_config_file(params string[] path)
    {
        var text = File.ReadAllText(RepoFile(path));

        // Secrets come from infra/.env only (git-ignored). The example file names every
        // variable, but each secret is left empty.
        foreach (var name in new[] { "DB_PASSWORD", "JWT_SECRET", "ENCRYPTION_KEY", "GEMINI_API_KEY", "AZURE_OPENAI_KEY",
                     "BHASHINI_API_KEY", "AZURE_SPEECH_KEY", "VAPID_PRIVATE_KEY", "SMS_GATEWAY_PASSWORD", "POSTGRES_ADMIN_PASSWORD" })
        {
            // [ \t] not \s: an empty value must not let the match run on into the next line.
            var m = Regex.Match(text, $@"^[ \t]*{name}[ \t]*=[ \t]*([^\s#]*)", RegexOptions.Multiline);
            Assert.True(!m.Success || m.Groups[1].Value.Length == 0 || m.Groups[1].Value.StartsWith('#'),
                $"{name} has a value in {string.Join('/', path)}");
        }
        Assert.DoesNotMatch(LongKey(), text);   // nothing that looks like a pasted key
    }

    [GeneratedRegex(@"[A-Za-z0-9_\-+/]{40,}={0,2}")]
    private static partial Regex LongKey();

    [Fact]
    public void Every_mobile_number_in_a_response_is_masked()
    {
        var protector = new FieldProtector(Convert.ToBase64String(new byte[32]));
        var p = protector.Protect("9876543210");

        Assert.Equal("XXXXXX3210", protector.MaskFromLast4(p.Last4));
        Assert.DoesNotContain("9876543210", System.Text.Encoding.UTF8.GetString(p.Cipher));   // encrypted at rest
    }
}
