using System.Net;
using WebPush;

namespace FariyadSetu.Api.Services;

/// <summary>Gone: the browser has dropped this subscription (404 / 410) - stop using it.</summary>
public record PushResult(bool Success, bool Gone, string? Error);

/// <summary>
/// Standard Web Push (RFC 8030 + VAPID), free and with no account: the browser's own push
/// service (Google's for Chrome on Android, Apple's for an iPhone home-screen app) carries
/// the message. Needs internet on both ends. Keys come from infra\gen-vapid.ps1.
/// </summary>
public interface IPushSender
{
    /// <summary>False when VAPID keys are not configured - push is then skipped, SMS takes over.</summary>
    bool Enabled { get; }

    string? PublicKey { get; }

    Task<PushResult> SendAsync(string endpoint, string p256dh, string auth, string payloadJson, CancellationToken ct = default);
}

public class WebPushSender : IPushSender
{
    private readonly WebPushClient _client = new();
    private readonly VapidDetails? _vapid;

    public WebPushSender(IConfiguration config)
    {
        var publicKey = config["VAPID_PUBLIC_KEY"];
        var privateKey = config["VAPID_PRIVATE_KEY"];
        var subject = config["VAPID_SUBJECT"];
        if (!string.IsNullOrWhiteSpace(publicKey) && !string.IsNullOrWhiteSpace(privateKey))
        {
            _vapid = new VapidDetails(string.IsNullOrWhiteSpace(subject) ? "mailto:team@example.com" : subject, publicKey, privateKey);
            PublicKey = publicKey;
        }
    }

    public bool Enabled => _vapid is not null;
    public string? PublicKey { get; }

    public async Task<PushResult> SendAsync(string endpoint, string p256dh, string auth, string payloadJson, CancellationToken ct = default)
    {
        if (_vapid is null) return new PushResult(false, false, "VAPID keys are not set in infra/.env (run infra\\gen-vapid.ps1).");

        try
        {
            var options = new Dictionary<string, object>
            {
                ["vapidDetails"] = _vapid,
                // Keep it for a day if the phone is off; a status older than that is stale anyway.
                ["TTL"] = 24 * 60 * 60,
            };
            await _client.SendNotificationAsync(new PushSubscription(endpoint, p256dh, auth), payloadJson, options, ct);
            return new PushResult(true, false, null);
        }
        catch (WebPushException ex)
        {
            var gone = ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone;
            return new PushResult(false, gone, $"Push service answered {(int)ex.StatusCode}: {ex.Message}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return new PushResult(false, false, $"Push service not reachable (is the laptop online?): {ex.Message}");
        }
    }
}
