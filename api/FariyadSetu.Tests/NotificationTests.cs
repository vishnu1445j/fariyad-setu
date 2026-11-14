using System.Net;
using System.Text;
using System.Text.Json;
using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace FariyadSetu.Tests;

/// <summary>Web Push + SMS (Step 8): who gets what, retries, fallbacks, and the real-SMS safety rule.</summary>
public class NotificationTests
{
    // ---------------------------------------------------------------- fakes

    private sealed class FakePush : IPushSender
    {
        public bool Enabled { get; set; } = true;
        public string? PublicKey => "test-key";
        public Queue<PushResult> Results { get; } = new();
        public List<string> Sent { get; } = new();

        public Task<PushResult> SendAsync(string endpoint, string p256dh, string auth, string payloadJson, CancellationToken ct = default)
        {
            Sent.Add(payloadJson);
            return Task.FromResult(Results.Count > 0 ? Results.Dequeue() : new PushResult(true, false, null));
        }
    }

    /// <summary>Stands in for the Android gateway: a REAL provider, so the safety rule applies.</summary>
    private sealed class FakeGateway : ISmsProvider
    {
        public string Name => AndroidGatewaySmsProvider.ProviderName;
        public List<(string Mobile, string Text)> Sent { get; } = new();
        public SmsResult Result { get; set; } = new(true, "gw-1", null);

        public Task<SmsResult> SendAsync(string mobile, string text, CancellationToken ct = default)
        {
            Sent.Add((mobile, text));
            return Task.FromResult(Result);
        }
    }

    private sealed class ListQueue : INotificationQueue
    {
        public List<Guid> Enqueued { get; } = new();
        public List<(Guid Id, TimeSpan Delay)> Scheduled { get; } = new();
        public void Enqueue(Guid notificationId) => Enqueued.Add(notificationId);
        public void Schedule(Guid notificationId, TimeSpan delay) => Scheduled.Add((notificationId, delay));
    }

    private sealed record Setup(TestWorld World, NotificationService Service, FakePush Push, FakeGateway Sms, ListQueue Queue);

    private static Setup Create(TestWorld world, ISmsProvider? sms = null)
    {
        var push = new FakePush();
        var gateway = sms as FakeGateway ?? new FakeGateway();
        var queue = new ListQueue();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["PUBLIC_BASE_URL"] = "https://demo.example" }).Build();
        var service = new NotificationService(world.Db, MessageTemplates.FromDataDir(CitizenTests.DataDir()), push,
            sms ?? gateway, queue, world.Protector, world.Clock, config, NullLogger<NotificationService>.Instance);
        return new Setup(world, service, push, gateway, queue);
    }

    private static TicketChanged Change(Ticket t, string kind, string? template, bool citizen, TicketStatus? to = null, params Guid[] officers) =>
        new(t.Id, t.TicketNo, kind, null, to, t.SlaStage, t.EscalationLevel, template, officers, citizen, null, DateTimeOffset.UtcNow);

    private static async Task<PushSubscription> Subscribe(TestWorld world, Guid citizenId, string endpoint = "https://push.example/a")
    {
        var sub = new PushSubscription { CitizenId = citizenId, Endpoint = endpoint, P256dh = "p", Auth = "a" };
        world.Db.PushSubscriptions.Add(sub);
        await world.Db.SaveChangesAsync();
        return sub;
    }

    // ---------------------------------------------------------------- planning

    [Fact]
    public async Task Registration_pushes_to_every_device_and_sends_an_SMS()
    {
        using var world = new TestWorld();
        var s = Create(world);
        var ticket = await world.FileWaterComplaintAsync();
        await Subscribe(world, ticket.CitizenId, "https://push.example/phone");
        await Subscribe(world, ticket.CitizenId, "https://push.example/tablet");

        var rows = await s.Service.PlanAsync(Change(ticket, "created", "ticket_registered", citizen: true));

        Assert.Equal(2, rows.Count(r => r.Channel == NotificationChannel.Push));
        var sms = Assert.Single(rows, r => r.Channel == NotificationChannel.Sms);    // a key event: SMS too
        Assert.Contains(ticket.TicketNo, sms.BodyGu);
        Assert.Contains($"https://demo.example/status/{ticket.TicketNo}", sms.BodyGu);   // SMS links are absolute
        Assert.Equal("XXXXXX3210", sms.ToMasked);                                     // never the full number
        Assert.All(rows, r => Assert.Equal(NotificationStatus.Pending, r.Status));
        Assert.Equal(3, s.Queue.Enqueued.Count);
    }

    [Fact]
    public async Task A_push_only_event_becomes_an_SMS_when_the_citizen_has_no_push()
    {
        using var world = new TestWorld();
        var s = Create(world);
        var ticket = await world.FileWaterComplaintAsync();

        var rows = await s.Service.PlanAsync(Change(ticket, "status", "assigned", citizen: true, TicketStatus.Assigned));

        var sms = Assert.Single(rows, r => r.Channel == NotificationChannel.Sms && r.CitizenId != null);
        Assert.Contains("push subscription", sms.Error);
        Assert.DoesNotContain(rows, r => r.Channel == NotificationChannel.Push);
    }

    [Fact]
    public async Task Assignment_tells_the_officer_by_SMS_and_a_breach_tells_the_TDO()
    {
        using var world = new TestWorld();
        var s = Create(world);
        var ticket = await world.FileWaterComplaintAsync();

        var assigned = await s.Service.PlanAsync(Change(ticket, "status", "assigned", true, TicketStatus.Assigned, world.Talati.Id));
        var breach = await s.Service.PlanAsync(Change(ticket, "escalation_l1", "escalation_l1_tdo", true, null, world.Tdo.Id));

        Assert.Contains(assigned, r => r.OfficerId == world.Talati.Id && r.TemplateKey == "officer_assigned");
        Assert.Contains(breach, r => r.OfficerId == world.Tdo.Id && r.TemplateKey == "escalation_l1_tdo");
        Assert.Contains(breach, r => r.CitizenId != null && r.TemplateKey == "deadline_passed");   // the citizen hears too
    }

    [Fact]
    public async Task A_50_percent_reminder_is_push_only_and_officers_have_no_push_yet()
    {
        using var world = new TestWorld();
        var s = Create(world);
        var ticket = await world.FileWaterComplaintAsync();

        var rows = await s.Service.PlanAsync(Change(ticket, "sla_reminder", "officer_reminder_50", false, null, world.Talati.Id));

        Assert.Empty(rows);
    }

    // ---------------------------------------------------------------- delivery

    [Fact]
    public async Task A_delivered_push_carries_the_complaint_link()
    {
        using var world = new TestWorld();
        var s = Create(world);
        var ticket = await world.FileWaterComplaintAsync();
        var sub = await Subscribe(world, ticket.CitizenId);
        var push = (await s.Service.PlanAsync(Change(ticket, "status", "in_progress", true, TicketStatus.InProgress))).Single();

        await s.Service.DeliverAsync(push.Id);

        Assert.Equal(NotificationStatus.Sent, push.Status);
        Assert.NotNull(sub.LastUsedAt);
        using var payload = JsonDocument.Parse(s.Push.Sent.Single());
        Assert.Equal($"/citizen/t/{ticket.TicketNo}", payload.RootElement.GetProperty("url").GetString());
        Assert.Equal("કામ શરૂ થયું", payload.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task A_dead_subscription_is_dropped_and_the_citizen_gets_an_SMS_instead()
    {
        using var world = new TestWorld();
        var s = Create(world);
        var ticket = await world.FileWaterComplaintAsync();
        var sub = await Subscribe(world, ticket.CitizenId);
        var push = (await s.Service.PlanAsync(Change(ticket, "status", "in_progress", true, TicketStatus.InProgress))).Single();
        s.Push.Results.Enqueue(new PushResult(false, Gone: true, "410 Gone"));

        await s.Service.DeliverAsync(push.Id);

        Assert.False(sub.IsActive);
        Assert.Equal(NotificationStatus.Failed, push.Status);
        var fallback = await world.Db.Notifications.SingleAsync(n => n.Channel == NotificationChannel.Sms);
        Assert.Contains("could not be delivered", fallback.Error);
        Assert.Contains(fallback.Id, s.Queue.Enqueued);
    }

    [Fact]
    public async Task A_failing_push_is_retried_as_new_rows_then_falls_back_to_SMS()
    {
        using var world = new TestWorld();
        var s = Create(world);
        var ticket = await world.FileWaterComplaintAsync();
        await Subscribe(world, ticket.CitizenId);
        var first = (await s.Service.PlanAsync(Change(ticket, "status", "in_progress", true, TicketStatus.InProgress))).Single();
        for (var i = 0; i < NotificationService.MaxAttempts; i++) s.Push.Results.Enqueue(new PushResult(false, false, "503 from push service"));

        await s.Service.DeliverAsync(first.Id);
        var (second, delay) = s.Queue.Scheduled.Single();
        Assert.Equal(TimeSpan.FromSeconds(30), delay);

        await s.Service.DeliverAsync(second);
        await s.Service.DeliverAsync(s.Queue.Scheduled.Last().Id);

        var pushes = await world.Db.Notifications.Where(n => n.Channel == NotificationChannel.Push).OrderBy(n => n.Attempt).ToListAsync();
        Assert.Equal(new[] { 1, 2, 3 }, pushes.Select(p => p.Attempt));           // every attempt is its own row
        Assert.All(pushes, p => Assert.Equal(NotificationStatus.Failed, p.Status));
        Assert.Single(await world.Db.Notifications.Where(n => n.Channel == NotificationChannel.Sms).ToListAsync());
    }

    [Fact]
    public async Task Real_SMS_only_reach_numbers_verified_by_OTP()
    {
        using var world = new TestWorld();
        var s = Create(world);
        var ticket = await world.FileWaterComplaintAsync();      // typed in: not verified
        var sms = (await s.Service.PlanAsync(Change(ticket, "created", "ticket_registered", true))).Single();

        await s.Service.DeliverAsync(sms.Id);

        Assert.Empty(s.Sms.Sent);                                 // the gateway phone was not used
        Assert.Equal(NotificationStatus.Sent, sms.Status);        // ...but it shows in the log
        Assert.Contains("not verified", sms.Provider);

        // Same citizen after signing in with an OTP: now it really goes out.
        var citizen = await world.Db.Citizens.SingleAsync(c => c.Id == ticket.CitizenId);
        citizen.MobileVerifiedAt = world.Clock.GetUtcNow();
        await world.Db.SaveChangesAsync();
        var again = (await s.Service.PlanAsync(Change(ticket, "status", "resolved", true, TicketStatus.Resolved))).Single();
        await s.Service.DeliverAsync(again.Id);

        Assert.Equal("9876543210", s.Sms.Sent.Single().Mobile);
        Assert.Equal(AndroidGatewaySmsProvider.ProviderName, again.Provider);
        Assert.Equal("gw-1", again.ProviderRef);
    }

    [Fact]
    public async Task Sample_officer_numbers_never_get_a_real_SMS()
    {
        using var world = new TestWorld();
        var s = Create(world);
        var p = world.Protector.Protect("9999900001");
        world.Tdo.MobileEnc = p.Cipher;
        world.Tdo.MobileLast4 = p.Last4;
        await world.Db.SaveChangesAsync();
        var ticket = await world.FileWaterComplaintAsync();

        var row = (await s.Service.PlanAsync(Change(ticket, "escalation_l1", "escalation_l1_tdo", false, null, world.Tdo.Id)))
            .Single(r => r.OfficerId == world.Tdo.Id);       // (the citizen is told too - "deadline passed")
        await s.Service.DeliverAsync(row.Id);

        Assert.Empty(s.Sms.Sent);
        Assert.Equal(NotificationStatus.Sent, row.Status);
        Assert.Contains("sample officer", row.Provider);
        Assert.Equal("XXXXXX0001", row.ToMasked);
    }

    [Fact]
    public async Task A_gateway_that_rejects_the_password_is_not_retried()
    {
        using var world = new TestWorld();
        var gateway = new FakeGateway { Result = new SmsResult(false, null, "401", Permanent: true) };
        var s = Create(world, gateway);
        var ticket = await world.FileWaterComplaintAsync();
        var citizen = await world.Db.Citizens.SingleAsync(c => c.Id == ticket.CitizenId);
        citizen.MobileVerifiedAt = world.Clock.GetUtcNow();
        await world.Db.SaveChangesAsync();
        var sms = (await s.Service.PlanAsync(Change(ticket, "created", "ticket_registered", true))).Single();

        await s.Service.DeliverAsync(sms.Id);

        Assert.Equal(NotificationStatus.Failed, sms.Status);
        Assert.Empty(s.Queue.Scheduled);
    }

    [Theory]
    [InlineData(70, 1)]
    [InlineData(71, 2)]
    [InlineData(134, 2)]
    [InlineData(135, 3)]
    public void Gujarati_SMS_segments_are_70_then_67_characters(int length, int segments) =>
        Assert.Equal(segments, NotificationService.SmsSegments(new string('ક', length)));

    [Fact]
    public void Every_citizen_SMS_template_fits_two_segments()
    {
        // Long SMS cost more and arrive in pieces: keep details behind the link (CLAUDE.md section 7).
        var templates = MessageTemplates.FromDataDir(CitizenTests.DataDir());
        var values = new Dictionary<string, string?>
        {
            ["ticket_no"] = "BTD-26-00412", ["category_gu"] = "પાણી પુરવઠો", ["due_date"] = "17/11/2026",
            ["link"] = "https://example.trycloudflare.com/status/BTD-26-00412", ["otp"] = "123456",
        };
        foreach (var key in new[] { "otp", "ticket_registered", "info_requested", "deadline_passed", "resolved", "reopened" })
        {
            var text = templates.Render(key, "sms_gu", values)!;
            Assert.True(NotificationService.SmsSegments(text) <= 2, $"{key}: {text.Length} chars");
        }
    }

    // ---------------------------------------------------------------- the Android gateway adapter

    private sealed class CaptureHandler : HttpMessageHandler
    {
        public HttpRequestMessage? Request;
        public string? Body;
        public HttpStatusCode Status = HttpStatusCode.Accepted;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(Status)
            {
                Content = new StringContent("""{"id":"abc123","state":"Pending"}""", Encoding.UTF8, "application/json")
            };
        }
    }

    private static (AndroidGatewaySmsProvider Provider, CaptureHandler Handler) Gateway(string url = "http://192.168.1.50:8080")
    {
        var handler = new CaptureHandler();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["SMS_GATEWAY_URL"] = url, ["SMS_GATEWAY_USER"] = "sms", ["SMS_GATEWAY_PASSWORD"] = "secret"
        }).Build();
        return (new AndroidGatewaySmsProvider(new HttpClient(handler), config, NullLogger<AndroidGatewaySmsProvider>.Instance), handler);
    }

    [Fact]
    public async Task The_gateway_gets_the_documented_local_server_request()
    {
        var (provider, handler) = Gateway();

        var result = await provider.SendAsync("98765 43210", "ફરિયાદ નં. BTD-26-00412 નોંધાઈ.");

        Assert.True(result.Success);
        Assert.Equal("abc123", result.ProviderRef);
        Assert.Equal(HttpMethod.Post, handler.Request!.Method);
        Assert.Equal("http://192.168.1.50:8080/message", handler.Request.RequestUri!.ToString());
        Assert.Equal("Basic", handler.Request.Headers.Authorization!.Scheme);
        Assert.Equal("sms:secret", Encoding.UTF8.GetString(Convert.FromBase64String(handler.Request.Headers.Authorization.Parameter!)));

        using var body = JsonDocument.Parse(handler.Body!);
        Assert.Equal("ફરિયાદ નં. BTD-26-00412 નોંધાઈ.", body.RootElement.GetProperty("textMessage").GetProperty("text").GetString());
        Assert.Equal("+919876543210", body.RootElement.GetProperty("phoneNumbers")[0].GetString());
    }

    [Fact]
    public async Task Wrong_gateway_credentials_are_a_permanent_failure_with_a_hint()
    {
        var (provider, handler) = Gateway();
        handler.Status = HttpStatusCode.Unauthorized;

        var result = await provider.SendAsync("9876543210", "x");

        Assert.False(result.Success);
        Assert.True(result.Permanent);
        Assert.Contains("SMS_GATEWAY_USER", result.Error);
    }

    // ---------------------------------------------------------------- OTP by SMS

    [Fact]
    public async Task Outside_demo_mode_the_OTP_goes_out_by_SMS()
    {
        using var world = new TestWorld();
        var gateway = new FakeGateway();
        var otp = CitizenTests.Otp(world, demo: false, sms: gateway);

        var r = await otp.RequestAsync("9876543210");

        Assert.True(r.Sent);
        Assert.Null(r.DemoOtp);                                   // never handed to the browser
        var (mobile, text) = gateway.Sent.Single();
        var code = new string(text.Where(char.IsDigit).ToArray());
        Assert.Equal(6, code.Length);
        Assert.True(otp.Verify(mobile, code));
    }
}
