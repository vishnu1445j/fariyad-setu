using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FariyadSetu.Api.Services;

/// <summary>
/// Success: the provider accepted the message (for the gateway: the phone queued it).
/// ProviderRef: the provider's id for the message, if it gave one.
/// Permanent: retrying cannot help (bad credentials, bad number).
/// </summary>
public record SmsResult(bool Success, string? ProviderRef, string? Error, bool Permanent = false);

/// <summary>
/// Sends one SMS (CLAUDE.md section 3). Choose with SMS_PROVIDER in infra/.env:
///   log              - nothing leaves the laptop; the notification table and the demo panel
///                      show exactly what would have been sent (default)
///   android_gateway  - a spare Android phone with a SIM running "SMS Gateway for Android"
///                      (docs/sms-gateway-setup.md)
/// Production: <see cref="DltSmsProvider"/>, the government DLT gateway (not built).
/// </summary>
public interface ISmsProvider
{
    string Name { get; }

    /// <summary>Sends one SMS to a 10-digit Indian mobile number.</summary>
    Task<SmsResult> SendAsync(string mobile, string text, CancellationToken ct = default);
}

/// <summary>Writes nothing anywhere: the notification row IS the log. Always "succeeds".</summary>
public class LogSmsProvider : ISmsProvider
{
    public const string ProviderName = "log";
    public string Name => ProviderName;

    public Task<SmsResult> SendAsync(string mobile, string text, CancellationToken ct = default) =>
        Task.FromResult(new SmsResult(true, $"log-{Guid.NewGuid():N}"[..16], null));
}

/// <summary>
/// "SMS Gateway for Android" (github.com/capcom6/android-sms-gateway), local server mode: the
/// phone exposes a REST API on the Wi-Fi at http://&lt;phone-ip&gt;:8080 with Basic auth.
///   POST /message   {"textMessage":{"text":"..."},"phoneNumbers":["+91..."]}
/// Checked against docs.sms-gate.app on 2026-11-14 (app v1.78). The phone's own Swagger page
/// at http://&lt;phone-ip&gt;:8080/docs is the final word - see docs/sms-gateway-setup.md.
///
/// A 2xx answer means the phone has QUEUED the SMS, not that it was delivered. We do not poll
/// the message state: the docs warn that a message can sit in "Processed" if a confirmation
/// is lost, and that retrying then can send it twice.
/// </summary>
public class AndroidGatewaySmsProvider : ISmsProvider
{
    public const string ProviderName = "android_gateway";
    public string Name => ProviderName;

    private readonly HttpClient _http;
    private readonly ILogger<AndroidGatewaySmsProvider> _log;

    public AndroidGatewaySmsProvider(HttpClient http, IConfiguration config, ILogger<AndroidGatewaySmsProvider> log)
    {
        _http = http;
        _log = log;

        var url = (config["SMS_GATEWAY_URL"] ?? "").TrimEnd('/');
        if (!string.IsNullOrWhiteSpace(url)) _http.BaseAddress = new Uri(url + "/");
        _http.Timeout = TimeSpan.FromSeconds(15);

        var user = config["SMS_GATEWAY_USER"] ?? "";
        var password = config["SMS_GATEWAY_PASSWORD"] ?? "";
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{password}")));
    }

    private sealed record TextMessage([property: JsonPropertyName("text")] string Text);

    private sealed record SendRequest(
        [property: JsonPropertyName("textMessage")] TextMessage TextMessage,
        [property: JsonPropertyName("phoneNumbers")] string[] PhoneNumbers,
        [property: JsonPropertyName("withDeliveryReport")] bool WithDeliveryReport);

    /// <summary>E.164 for India: +91 and the 10 digits.</summary>
    public static string ToE164(string mobile) => "+91" + FieldProtector.Normalise(mobile);

    public async Task<SmsResult> SendAsync(string mobile, string text, CancellationToken ct = default)
    {
        if (_http.BaseAddress is null)
        {
            return new SmsResult(false, null, "SMS_GATEWAY_URL is empty in infra/.env.", Permanent: true);
        }

        try
        {
            var body = new SendRequest(new TextMessage(text), new[] { ToE164(mobile) }, true);
            using var response = await _http.PostAsJsonAsync("message", body, ct);
            var raw = await response.Content.ReadAsStringAsync(ct);

            if (response.IsSuccessStatusCode)
            {
                string? id = null;
                try
                {
                    using var doc = JsonDocument.Parse(raw);
                    if (doc.RootElement.TryGetProperty("id", out var idProp)) id = idProp.GetString();
                }
                catch (JsonException) { /* accepted, just no id we can read */ }
                return new SmsResult(true, id, null);
            }

            var error = $"Gateway answered {(int)response.StatusCode}: {Trim(raw)}";
            // Wrong user/password or a request the app refuses will not get better by retrying.
            var permanent = response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.BadRequest;
            if (response.StatusCode == HttpStatusCode.Unauthorized) error += " - check SMS_GATEWAY_USER / SMS_GATEWAY_PASSWORD.";
            return new SmsResult(false, null, error, permanent);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            // The phone is off, asleep, or on another Wi-Fi: worth trying again shortly.
            _log.LogWarning("SMS gateway unreachable at {Url}: {Message}", _http.BaseAddress, ex.Message);
            return new SmsResult(false, null, $"Gateway phone not reachable at {_http.BaseAddress}: {ex.Message}");
        }
    }

    private static string Trim(string s) => s.Length > 300 ? s[..300] + "…" : s;
}

/// <summary>
/// PRODUCTION ONLY - not built. Government SMS must go through a DLT-registered sender ID and
/// pre-approved templates (TRAI rules), via the state's SMS gateway or an empanelled aggregator.
/// See docs/production-channels.md.
/// </summary>
public class DltSmsProvider : ISmsProvider
{
    public string Name => "dlt";

    public Task<SmsResult> SendAsync(string mobile, string text, CancellationToken ct = default) =>
        throw new NotImplementedException(
            "The government DLT SMS gateway is a production channel. It needs a DLT-registered sender ID and approved templates - see docs/production-channels.md.");
}

/// <summary>
/// A messaging app the citizen already uses, as a production channel next to our own PWA
/// (CLAUDE.md section 1). Same templates, same notification log. Not built for the demo.
/// </summary>
public interface IChatChannel
{
    string Name { get; }

    /// <summary>Sends one message to a citizen on this channel.</summary>
    Task<SmsResult> SendAsync(string mobile, string text, CancellationToken ct = default);
}

/// <summary>
/// PRODUCTION ONLY - WhatsApp Business Cloud API. Needs a verified business, approved message
/// templates, and is billed per message (service replies too, from 1 Oct 2026).
/// See docs/production-channels.md.
/// </summary>
public class WhatsAppChatChannel : IChatChannel
{
    public string Name => "whatsapp";

    public Task<SmsResult> SendAsync(string mobile, string text, CancellationToken ct = default) =>
        throw new NotImplementedException("WhatsApp is a production channel - see docs/production-channels.md.");
}

/// <summary>PRODUCTION ONLY - a Telegram bot. Free, but few citizens in Botad use Telegram. See docs/production-channels.md.</summary>
public class TelegramChatChannel : IChatChannel
{
    public string Name => "telegram";

    public Task<SmsResult> SendAsync(string mobile, string text, CancellationToken ct = default) =>
        throw new NotImplementedException("Telegram is a production channel - see docs/production-channels.md.");
}
