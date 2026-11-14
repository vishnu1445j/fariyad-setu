using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace FariyadSetu.Tests;

/// <summary>The citizen app's sign-in, chat bubbles and replies (Step 7).</summary>
public class CitizenTests
{
    internal static OtpService Otp(TestWorld world, bool demo = true, ISmsProvider? sms = null) =>
        new(new MemoryCache(new MemoryCacheOptions()), world.Protector, world.Clock,
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["DEMO_MODE"] = demo ? "true" : "false" }).Build(),
            NullLogger<OtpService>.Instance, sms ?? new LogSmsProvider(), MessageTemplates.FromDataDir(DataDir()));

    // ---------------------------------------------------------------- OTP

    [Fact]
    public async Task Demo_mode_signs_in_with_the_fixed_code_once()
    {
        using var world = new TestWorld();
        var otp = Otp(world);

        var sent = await otp.RequestAsync("98765 43210");
        Assert.True(sent.Sent);
        Assert.Equal("123456", sent.DemoOtp);

        Assert.True(otp.Verify("+91 9876543210", "123456"));    // same number, written differently
        Assert.False(otp.Verify("9876543210", "123456"));       // one use only
    }

    [Fact]
    public async Task A_wrong_code_five_times_burns_the_code()
    {
        using var world = new TestWorld();
        var otp = Otp(world);
        await otp.RequestAsync("9876543210");

        for (var i = 0; i < OtpService.MaxTries; i++) Assert.False(otp.Verify("9876543210", "000000"));

        Assert.False(otp.Verify("9876543210", "123456"));       // even the right one, now
    }

    [Fact]
    public async Task A_code_expires_after_five_minutes()
    {
        using var world = new TestWorld();
        var otp = Otp(world);
        await otp.RequestAsync("9876543210");

        world.Clock.Advance(OtpService.Lifetime + TimeSpan.FromSeconds(1));

        Assert.False(otp.Verify("9876543210", "123456"));
    }

    [Fact]
    public async Task Codes_cannot_be_asked_for_in_a_burst()
    {
        // Real SMS only: a burst would drain the SIM and flood someone's inbox.
        using var world = new TestWorld();
        var otp = Otp(world, demo: false, sms: new RecordingSms());

        Assert.True((await otp.RequestAsync("9876543210")).Sent);
        var again = await otp.RequestAsync("9876543210");
        Assert.False(again.Sent);
        Assert.InRange(again.RetryAfterSeconds, 1, 30);

        world.Clock.Advance(OtpService.ResendAfter);
        Assert.True((await otp.RequestAsync("9876543210")).Sent);
    }

    [Fact]
    public async Task In_demo_mode_the_presenter_can_sign_in_again_and_again()
    {
        // Nothing is sent and the code is public: a send limit would only block rehearsals.
        using var world = new TestWorld();
        var otp = Otp(world);

        for (var i = 0; i < OtpService.MaxPerHour + 2; i++)
        {
            Assert.True((await otp.RequestAsync("9876543210")).Sent);
            Assert.True(otp.Verify("9876543210", OtpService.DemoOtp));
        }
    }

    private sealed class RecordingSms : ISmsProvider
    {
        public string Name => "android_gateway";
        public Task<SmsResult> SendAsync(string mobile, string text, CancellationToken ct = default) =>
            Task.FromResult(new SmsResult(true, "x", null));
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("5876543210")]      // Indian mobiles start 6-9
    [InlineData("")]
    public async Task Only_indian_mobile_numbers_are_accepted(string mobile)
    {
        using var world = new TestWorld();
        Assert.False((await Otp(world).RequestAsync(mobile)).Sent);
    }

    [Fact]
    public async Task Outside_demo_mode_no_code_is_pretended_to_be_sent()
    {
        // With SMS_PROVIDER=log a code can never reach the citizen. Saying "sent" would strand them.
        using var world = new TestWorld();
        var r = await Otp(world, demo: false).RequestAsync("9876543210");

        Assert.False(r.Sent);
        Assert.Null(r.DemoOtp);
        Assert.NotNull(r.Error);
    }

    // ---------------------------------------------------------------- who may call what

    private static async Task<bool> Allowed(ClaimsPrincipal user, string? policy)
    {
        var services = new ServiceCollection().AddLogging().AddAuthorization(AuthPolicies.Configure).BuildServiceProvider();
        var auth = services.GetRequiredService<IAuthorizationService>();
        var options = services.GetRequiredService<Microsoft.Extensions.Options.IOptions<AuthorizationOptions>>().Value;
        var p = policy is null ? options.DefaultPolicy : options.GetPolicy(policy)!;
        return (await auth.AuthorizeAsync(user, null, p)).Succeeded;
    }

    private static ClaimsPrincipal FromToken(string token) =>
        new(new ClaimsIdentity(new JwtSecurityTokenHandler().ReadJwtToken(token).Claims, "Bearer"));

    [Fact]
    public async Task A_citizen_token_opens_citizen_endpoints_and_nothing_an_officer_uses()
    {
        using var world = new TestWorld();
        var jwt = new JwtTokenService(new string('k', 40));
        var citizen = FromToken(jwt.CreateCitizenToken(new Citizen()).Token);
        var officer = FromToken(jwt.CreateToken(world.Talati).Token);

        Assert.False(await Allowed(citizen, null));                                  // plain [Authorize]
        Assert.True(await Allowed(citizen, JwtTokenService.CitizenPolicy));
        Assert.True(await Allowed(citizen, JwtTokenService.AnyUserPolicy));

        Assert.True(await Allowed(officer, null));
        Assert.False(await Allowed(officer, JwtTokenService.CitizenPolicy));         // an officer is not "my complaints"
        Assert.True(await Allowed(officer, JwtTokenService.AnyUserPolicy));
    }

    // ---------------------------------------------------------------- templates and chat

    internal static string DataDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "data", "templates.json"))) dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? throw new DirectoryNotFoundException("data/templates.json"), "data");
    }

    private static CitizenChatWriter Writer(TestWorld world) =>
        new(world.Db, MessageTemplates.FromDataDir(DataDir()), world.Clock);

    [Fact]
    public void Templates_fill_every_placeholder_and_never_show_raw_braces()
    {
        var templates = MessageTemplates.FromDataDir(DataDir());

        var text = templates.Render("ticket_registered", "chat_gu",
            new Dictionary<string, string?> { ["ticket_no"] = "BTD-26-00001", ["category_gu"] = "પાણી" })!;

        Assert.Contains("BTD-26-00001", text);
        Assert.Contains("પાણી", text);
        Assert.DoesNotContain("{", text);                 // the village was not given: "-", not "{village_gu}"
        Assert.Null(templates.Render("no_such_template", "chat_gu", new Dictionary<string, string?>()));
    }

    [Fact]
    public async Task Filing_writes_a_registered_bubble_with_the_status_link()
    {
        using var world = new TestWorld();
        var ticket = await world.FileWaterComplaintAsync();

        var m = await Writer(world).AddAsync(ticket.Id, "ticket_registered");
        await world.Db.SaveChangesAsync();

        Assert.NotNull(m);
        Assert.Equal(ChatDirection.Outbound, m!.Direction);
        Assert.Equal(ticket.CitizenId, m.CitizenId);
        Assert.Contains(ticket.TicketNo, m.BodyGu);
        Assert.Contains($"/status/{ticket.TicketNo}", m.BodyGu);   // relative: works on any host the app is opened on
        Assert.Contains(world.WaterNoSupply.NameGu, m.BodyGu);
    }

    [Fact]
    public async Task A_duplicate_is_told_the_number_of_the_original()
    {
        using var world = new TestWorld();
        var original = await world.FileWaterComplaintAsync("9876543210");
        var copy = await world.FileWaterComplaintAsync("9123456780");
        copy.DuplicateOfId = original.Id;
        await world.Db.SaveChangesAsync();

        var m = await Writer(world).AddAsync(copy.Id, "duplicate_linked");

        Assert.Contains(original.TicketNo, m!.BodyGu);
        Assert.DoesNotContain(copy.TicketNo, m.BodyGu);
    }

    [Fact]
    public void Status_changes_and_a_breach_reach_the_chat_but_officer_only_events_do_not()
    {
        TicketChanged Change(string kind, string? template, bool citizen) =>
            new(Guid.NewGuid(), "BTD-26-00001", kind, null, null, SlaStage.None, 0, template, Array.Empty<Guid>(), citizen, null, DateTimeOffset.UtcNow);

        Assert.Equal("resolved", CitizenChatWriter.TemplateForEvent(Change("status", "resolved", true)));
        Assert.Equal("deadline_passed", CitizenChatWriter.TemplateForEvent(Change("escalation_l1", "escalation_l1_tdo", false)));
        Assert.Null(CitizenChatWriter.TemplateForEvent(Change("sla_reminder", "officer_reminder_50", false)));
        Assert.Null(CitizenChatWriter.TemplateForEvent(Change("status", null, false)));    // triage
    }

    // ---------------------------------------------------------------- replies and filing

    [Fact]
    public async Task A_citizen_reply_answers_the_officer_and_restarts_the_clock()
    {
        using var world = new TestWorld();
        var service = world.Tickets();
        var ticket = await world.FileWaterComplaintAsync();
        await service.ApplyActionAsync(ticket.Id, world.Talati, new TicketActionRequest("start", null, null, null, null));
        await service.ApplyActionAsync(ticket.Id, world.Talati, new TicketActionRequest("ask_info", null, null, "કઈ શેરીમાં?", null));
        Assert.NotNull(ticket.PausedAt);

        world.Clock.Advance(TimeSpan.FromHours(3));
        await service.CitizenReplyAsync(ticket.Id, "મંદિર વાળી શેરી");

        Assert.Equal(TicketStatus.InProgress, ticket.Status);
        Assert.Null(ticket.PausedAt);
        Assert.True(await world.Db.TicketEvents.AnyAsync(e => e.TicketId == ticket.Id && e.Type == TicketEventType.CitizenReplied));
    }

    [Fact]
    public async Task A_message_when_nobody_asked_is_recorded_without_changing_the_status()
    {
        using var world = new TestWorld();
        var ticket = await world.FileWaterComplaintAsync();
        var before = ticket.Status;

        await world.Tickets().CitizenReplyAsync(ticket.Id, "હજી પાણી નથી");

        Assert.Equal(before, ticket.Status);
        Assert.True(await world.Db.TicketEvents.AnyAsync(e =>
            e.TicketId == ticket.Id && e.Type == TicketEventType.RemarkAdded && e.ActorKind == ActorKind.Citizen));
    }

    [Fact]
    public async Task The_app_s_client_ref_and_location_are_kept_on_the_ticket()
    {
        using var world = new TestWorld();
        var ticket = await world.Tickets().CreateAsync(new CreateTicketRequest(
            "અમારા ગામમાં ત્રણ દિવસથી પાણી નથી આવતું", "9876543210", null, world.Village.Code, null,
            world.WaterNoSupply.Code, TicketChannel.CitizenApp, null,
            new GeoPoint(22.17, 71.66, 25), "app-7f3a"));

        Assert.Equal("app-7f3a", ticket.ClientRef);
        Assert.Equal((22.17, 71.66, 25.0), (ticket.GpsLat!.Value, ticket.GpsLng!.Value, ticket.GpsAccuracyM!.Value));
    }
}
