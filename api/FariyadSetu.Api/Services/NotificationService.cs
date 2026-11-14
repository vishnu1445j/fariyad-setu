using System.Text.Json;
using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using Hangfire;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Services;

/// <summary>Where the delivery of one notification row is queued. Hangfire in the app, a list in tests.</summary>
public interface INotificationQueue
{
    void Enqueue(Guid notificationId);
    void Schedule(Guid notificationId, TimeSpan delay);
}

public class HangfireNotificationQueue : INotificationQueue
{
    private readonly IBackgroundJobClient _jobs;
    public HangfireNotificationQueue(IBackgroundJobClient jobs) => _jobs = jobs;

    public void Enqueue(Guid notificationId) =>
        _jobs.Enqueue<NotificationDeliveryJob>(j => j.RunAsync(notificationId));

    public void Schedule(Guid notificationId, TimeSpan delay) =>
        _jobs.Schedule<NotificationDeliveryJob>(j => j.RunAsync(notificationId), delay);
}

/// <summary>The Hangfire job: deliver one notification row. Stored in PostgreSQL, so a restart does not lose it.</summary>
public class NotificationDeliveryJob
{
    private readonly INotificationService _notifications;
    public NotificationDeliveryJob(INotificationService notifications) => _notifications = notifications;

    // Retries are ours (a new row per attempt, so every attempt is visible), not Hangfire's.
    [AutomaticRetry(Attempts = 0)]
    public Task RunAsync(Guid notificationId) => _notifications.DeliverAsync(notificationId);
}

/// <summary>
/// Push notifications and SMS (CLAUDE.md section 7, Step 8).
///
/// For every change on the event bus:
///   citizen - Web Push to every live subscription of theirs; SMS for the key events the
///             template lists (registered, info requested, deadline passed, resolved,
///             reopened), and as the fallback whenever push cannot reach them
///   officers - SMS where the template asks for it (assignment, 80% warning, L1 to the TDO,
///             L2 to the DDO). Officer push needs an officer app: production.
///
/// Every attempt is its own row in the notification table, created Pending and then marked
/// Sent / Failed / Skipped. A failed attempt is retried as a new row by a scheduled Hangfire
/// job (30 s, then 2 min); after the last one a push falls back to SMS.
///
/// Safety in android_gateway mode: real SMS only to citizens who verified their number by OTP.
/// Officer numbers in /data are fake samples and an operator may mistype a number, so those
/// go to the log instead - and the row says so.
/// </summary>
public interface INotificationService
{
    /// <summary>Creates the Pending rows for one change and queues their delivery.</summary>
    Task<IReadOnlyList<Notification>> PlanAsync(TicketChanged change, CancellationToken ct = default);

    /// <summary>Delivers one row (a Hangfire job calls this).</summary>
    Task DeliverAsync(Guid notificationId, CancellationToken ct = default);
}

public class NotificationService : INotificationService
{
    public const int MaxAttempts = 3;
    public static readonly TimeSpan[] RetryDelays = { TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2) };

    /// <summary>Gujarati SMS is UCS-2: 70 characters fit one segment, 67 per part after that.</summary>
    public static int SmsSegments(string text) => text.Length <= 70 ? 1 : (int)Math.Ceiling(text.Length / 67.0);

    private readonly AppDbContext _db;
    private readonly IMessageTemplates _templates;
    private readonly IPushSender _push;
    private readonly ISmsProvider _sms;
    private readonly LogSmsProvider _logSms = new();
    private readonly INotificationQueue _queue;
    private readonly IFieldProtector _protector;
    private readonly TimeProvider _time;
    private readonly ILogger<NotificationService> _log;
    private readonly string _publicBaseUrl;

    public NotificationService(
        AppDbContext db, IMessageTemplates templates, IPushSender push, ISmsProvider sms,
        INotificationQueue queue, IFieldProtector protector, TimeProvider time, IConfiguration config,
        ILogger<NotificationService> log)
    {
        _db = db;
        _templates = templates;
        _push = push;
        _sms = sms;
        _queue = queue;
        _protector = protector;
        _time = time;
        _log = log;
        _publicBaseUrl = (config["PUBLIC_BASE_URL"] ?? "").TrimEnd('/');
    }

    // ------------------------------------------------------------------ planning

    public async Task<IReadOnlyList<Notification>> PlanAsync(TicketChanged change, CancellationToken ct = default)
    {
        var rows = new List<Notification>();
        var ticket = await TemplateValues.LoadTicketAsync(_db, change.TicketId, ct);
        if (ticket is null) return rows;

        var now = _time.GetUtcNow();

        // ---- the citizen
        var citizenKey = CitizenChatWriter.TemplateForEvent(change);
        if (citizenKey is not null)
        {
            var channels = _templates.Channels(citizenKey);
            var wantsPush = channels.Contains("push") && _templates.Has(citizenKey, "push_title_gu");
            var wantsSms = channels.Contains("sms");

            var subscriptions = wantsPush && _push.Enabled
                ? await _db.PushSubscriptions.Where(s => s.CitizenId == ticket.CitizenId && s.IsActive).ToListAsync(ct)
                : new List<PushSubscription>();

            if (wantsPush)
            {
                var values = await TemplateValues.BuildAsync(_db, ticket, citizenKey, "", now, ct);
                foreach (var sub in subscriptions)
                {
                    rows.Add(NewRow(ticket, citizenKey, NotificationChannel.Push, now,
                        _templates.Render(citizenKey, "push_title_gu", values) + " - " + _templates.Render(citizenKey, "push_body_gu", values),
                        _templates.Render(citizenKey, "push_title_en", values) + " - " + _templates.Render(citizenKey, "push_body_en", values),
                        citizenId: ticket.CitizenId, providerRef: sub.Id.ToString()));
                }
            }

            // SMS when the template asks for it, or when push has nobody to reach.
            var pushReachesNobody = wantsPush && subscriptions.Count == 0;
            if (wantsSms || pushReachesNobody)
            {
                var sms = await NewCitizenSmsAsync(ticket, citizenKey, now, ct);
                if (sms is not null)
                {
                    if (!wantsSms) sms.Error = _push.Enabled ? "SMS because the citizen has no push subscription" : "SMS because push is not configured (VAPID keys empty)";
                    rows.Add(sms);
                }
            }
        }

        // ---- officers
        var officerKey = OfficerTemplateFor(change);
        if (officerKey is not null && change.NotifyOfficerIds.Count > 0 && _templates.Channels(officerKey).Contains("sms"))
        {
            var values = await TemplateValues.BuildAsync(_db, ticket, officerKey, _publicBaseUrl, now, ct);
            var officers = await _db.Officers.Where(o => change.NotifyOfficerIds.Contains(o.Id)).ToListAsync(ct);
            foreach (var officer in officers)
            {
                rows.Add(NewRow(ticket, officerKey, NotificationChannel.Sms, now,
                    _templates.Render(officerKey, "sms_gu", values), _templates.Render(officerKey, "sms_en", values),
                    officerId: officer.Id, toMasked: _protector.MaskFromLast4(officer.MobileLast4)));
            }
        }

        if (rows.Count == 0) return rows;
        _db.Notifications.AddRange(rows);
        await _db.SaveChangesAsync(ct);
        foreach (var row in rows) _queue.Enqueue(row.Id);
        return rows;
    }

    /// <summary>The officer-facing template for an event: assignment, or the escalation rung's own.</summary>
    public static string? OfficerTemplateFor(TicketChanged change) => change switch
    {
        { Kind: "status", ToStatus: TicketStatus.Assigned } => "officer_assigned",
        { Kind: "sla_reminder" or "sla_warning" or "escalation_l1" or "escalation_l2", TemplateKey: { } key } => key,
        _ => null
    };

    private async Task<Notification?> NewCitizenSmsAsync(Ticket ticket, string key, DateTimeOffset now, CancellationToken ct)
    {
        var values = await TemplateValues.BuildAsync(_db, ticket, key, _publicBaseUrl, now, ct);
        var gu = _templates.Render(key, "sms_gu", values);
        var en = _templates.Render(key, "sms_en", values);
        if (gu is null)
        {
            // No SMS text for this event (it is normally push-only): say it with the push words.
            var title = _templates.Render(key, "push_title_gu", values);
            if (title is null) return null;
            gu = $"{title}: {_templates.Render(key, "push_body_gu", values)}";
            en = $"{_templates.Render(key, "push_title_en", values)}: {_templates.Render(key, "push_body_en", values)}";
        }

        var citizen = await _db.Citizens.AsNoTracking().FirstAsync(c => c.Id == ticket.CitizenId, ct);
        return NewRow(ticket, key, NotificationChannel.Sms, now, gu, en,
            citizenId: citizen.Id, toMasked: _protector.MaskFromLast4(citizen.MobileLast4));
    }

    private static Notification NewRow(
        Ticket ticket, string key, NotificationChannel channel, DateTimeOffset now, string? gu, string? en,
        Guid? citizenId = null, Guid? officerId = null, string? toMasked = null, string? providerRef = null, int attempt = 1) =>
        new()
        {
            TicketId = ticket.Id,
            CitizenId = citizenId,
            OfficerId = officerId,
            Channel = channel,
            TemplateKey = key,
            BodyGu = gu,
            BodyEn = en,
            ToMasked = toMasked,
            ProviderRef = providerRef,
            Status = NotificationStatus.Pending,
            Attempt = attempt,
            CreatedAt = now
        };

    // ------------------------------------------------------------------ delivery

    public async Task DeliverAsync(Guid notificationId, CancellationToken ct = default)
    {
        var row = await _db.Notifications.FirstOrDefaultAsync(n => n.Id == notificationId, ct);
        if (row is null || row.Status != NotificationStatus.Pending) return;   // already handled

        bool success;
        bool retryable;
        switch (row.Channel)
        {
            case NotificationChannel.Push:
                (success, retryable) = await DeliverPushAsync(row, ct);
                break;
            case NotificationChannel.Sms:
                (success, retryable) = await DeliverSmsAsync(row, ct);
                break;
            default:
                row.Status = NotificationStatus.Skipped;
                success = true;
                retryable = false;
                break;
        }

        if (success)
        {
            row.SentAt = _time.GetUtcNow();
            await _db.SaveChangesAsync(ct);
            return;
        }

        // A new row for the next attempt, so every attempt stays visible.
        if (retryable && row.Attempt < MaxAttempts)
        {
            var next = Copy(row, row.Attempt + 1);
            _db.Notifications.Add(next);
            await _db.SaveChangesAsync(ct);
            _queue.Schedule(next.Id, RetryDelays[Math.Min(row.Attempt - 1, RetryDelays.Length - 1)]);
            return;
        }

        await _db.SaveChangesAsync(ct);

        // A push that will never arrive: make sure the citizen hears by SMS instead.
        if (row.Channel == NotificationChannel.Push) await FallBackToSmsAsync(row, ct);
    }

    private async Task<(bool Success, bool Retryable)> DeliverPushAsync(Notification row, CancellationToken ct)
    {
        var sub = Guid.TryParse(row.ProviderRef, out var subId)
            ? await _db.PushSubscriptions.FirstOrDefaultAsync(s => s.Id == subId, ct)
            : null;
        row.Provider = "webpush";

        if (sub is null || !sub.IsActive)
        {
            Fail(row, NotificationStatus.Skipped, "The subscription was removed");
            return (false, false);
        }

        var ticketNo = await _db.Tickets.Where(t => t.Id == row.TicketId).Select(t => t.TicketNo).FirstOrDefaultAsync(ct);
        var (title, body) = Split(row.BodyGu);
        var payload = JsonSerializer.Serialize(new
        {
            title,
            body,
            url = ticketNo is null ? "/citizen" : $"/citizen/t/{ticketNo}",
            // One notification per complaint on the phone: a newer status replaces the older one.
            tag = ticketNo ?? "fariyad-setu",
            lang = "gu"
        });

        var result = await _push.SendAsync(sub.Endpoint, sub.P256dh, sub.Auth, payload, ct);
        if (result.Success)
        {
            row.Status = NotificationStatus.Sent;
            sub.LastUsedAt = _time.GetUtcNow();
            return (true, false);
        }

        if (result.Gone)
        {
            // The browser unsubscribed or the app was uninstalled: never use it again.
            sub.IsActive = false;
            Fail(row, NotificationStatus.Failed, (result.Error ?? "Gone") + " - subscription removed");
            return (false, false);
        }

        Fail(row, NotificationStatus.Failed, result.Error);
        return (false, true);
    }

    private async Task<(bool Success, bool Retryable)> DeliverSmsAsync(Notification row, CancellationToken ct)
    {
        string? mobile = null;
        var real = false;
        string? heldBack = null;

        if (row.CitizenId is { } citizenId)
        {
            var citizen = await _db.Citizens.AsNoTracking().FirstOrDefaultAsync(c => c.Id == citizenId, ct);
            if (citizen is not null)
            {
                mobile = _protector.Unprotect(citizen.MobileEnc);
                real = citizen.MobileVerifiedAt is not null;
                heldBack = real ? null : "not sent: number not verified by OTP";
            }
        }
        else if (row.OfficerId is { } officerId)
        {
            var officer = await _db.Officers.AsNoTracking().FirstOrDefaultAsync(o => o.Id == officerId, ct);
            if (officer?.MobileEnc is { } enc) mobile = _protector.Unprotect(enc);
            // Officer numbers in /data are samples (99999xxxxx) until the DDO office confirms them.
            heldBack = "not sent: sample officer number";
        }

        if (mobile is null)
        {
            Fail(row, NotificationStatus.Skipped, "No mobile number on record");
            return (false, false);
        }

        var provider = real || _sms is LogSmsProvider ? _sms : _logSms;
        row.Provider = provider == _sms || heldBack is null ? provider.Name : $"{provider.Name} ({heldBack})";

        var text = row.BodyGu ?? row.BodyEn ?? "";
        var result = await provider.SendAsync(mobile, text, ct);
        if (result.Success)
        {
            row.Status = NotificationStatus.Sent;
            row.ProviderRef = result.ProviderRef;
            return (true, false);
        }

        Fail(row, NotificationStatus.Failed, result.Error);
        return (false, !result.Permanent);
    }

    private async Task FallBackToSmsAsync(Notification failedPush, CancellationToken ct)
    {
        // One fallback per message, however many of the citizen's devices failed.
        var already = await _db.Notifications.AnyAsync(n =>
            n.TicketId == failedPush.TicketId && n.TemplateKey == failedPush.TemplateKey &&
            n.Channel == NotificationChannel.Sms && n.CitizenId == failedPush.CitizenId, ct);
        if (already) return;

        // Still a push that worked for this message on another device? Then no SMS.
        var deliveredElsewhere = await _db.Notifications.AnyAsync(n =>
            n.TicketId == failedPush.TicketId && n.TemplateKey == failedPush.TemplateKey &&
            n.Channel == NotificationChannel.Push && n.Status == NotificationStatus.Sent, ct);
        if (deliveredElsewhere) return;

        var ticket = await TemplateValues.LoadTicketAsync(_db, failedPush.TicketId!.Value, ct);
        if (ticket is null) return;

        var sms = await NewCitizenSmsAsync(ticket, failedPush.TemplateKey, _time.GetUtcNow(), ct);
        if (sms is null) return;
        sms.Error = "SMS because the push notification could not be delivered";
        _db.Notifications.Add(sms);
        await _db.SaveChangesAsync(ct);
        _queue.Enqueue(sms.Id);
    }

    private void Fail(Notification row, NotificationStatus status, string? error)
    {
        row.Status = status;
        row.Error = error is { Length: > 1000 } ? error[..1000] : error;
        _log.LogWarning("Notification {Channel} {Template} attempt {Attempt}: {Error}", row.Channel, row.TemplateKey, row.Attempt, row.Error);
    }

    private Notification Copy(Notification row, int attempt) => new()
    {
        TicketId = row.TicketId,
        CitizenId = row.CitizenId,
        OfficerId = row.OfficerId,
        Channel = row.Channel,
        TemplateKey = row.TemplateKey,
        BodyGu = row.BodyGu,
        BodyEn = row.BodyEn,
        ToMasked = row.ToMasked,
        ProviderRef = row.Channel == NotificationChannel.Push ? row.ProviderRef : null,
        Status = NotificationStatus.Pending,
        Attempt = attempt,
        CreatedAt = _time.GetUtcNow()
    };

    /// <summary>Push rows store "title - body" in one field; split it back for the payload.</summary>
    private static (string Title, string Body) Split(string? text)
    {
        if (string.IsNullOrEmpty(text)) return ("ફરિયાદ સેતુ", "");
        var i = text.IndexOf(" - ", StringComparison.Ordinal);
        return i < 0 ? (text, "") : (text[..i], text[(i + 3)..]);
    }
}
