using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;

namespace FariyadSetu.Api.Services;

public record OtpRequestResult(bool Sent, int RetryAfterSeconds, string? DemoOtp, string? Error);

/// <summary>
/// The citizen's mobile OTP (CLAUDE.md section 7, step 1).
///
/// Codes live in memory only: five minutes, five tries, one use. Losing them on a restart is
/// harmless - the citizen asks for a new one. Only a hash of each code is kept, so a memory
/// dump does not hand out sign-ins.
///
/// DEMO_MODE: the code is always 123456 and nothing is sent. Otherwise a random code goes out
/// by SMS through the SMS provider (Step 8), and the attempt is logged in the notification
/// table with the code masked. With SMS_PROVIDER=log outside demo mode a code could never
/// reach anyone, so the request is refused honestly instead of pretending it was sent.
/// </summary>
public interface IOtpService
{
    Task<OtpRequestResult> RequestAsync(string mobile, CancellationToken ct = default);
    bool Verify(string mobile, string code);
}

public class OtpService : IOtpService
{
    public const string DemoOtp = "123456";
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan ResendAfter = TimeSpan.FromSeconds(30);
    public const int MaxTries = 5;
    public const int MaxPerHour = 5;

    private readonly IMemoryCache _cache;
    private readonly ISmsProvider _sms;
    private readonly IMessageTemplates _templates;
    private readonly IServiceScopeFactory? _scopes;
    private readonly IFieldProtector _protector;
    private readonly TimeProvider _time;
    private readonly ILogger<OtpService> _log;
    private readonly bool _demoMode;

    private sealed class Pending
    {
        public required byte[] CodeHash { get; init; }
        public required DateTimeOffset ExpiresAt { get; init; }
        public int Tries;
    }

    private sealed class SendLog
    {
        public readonly List<DateTimeOffset> SentAt = new();
    }

    public OtpService(
        IMemoryCache cache, IFieldProtector protector, TimeProvider time, IConfiguration config, ILogger<OtpService> log,
        ISmsProvider sms, IMessageTemplates templates, IServiceScopeFactory? scopes = null)
    {
        _cache = cache;
        _sms = sms;
        _templates = templates;
        _scopes = scopes;
        _protector = protector;
        _time = time;
        _log = log;
        _demoMode = config["DEMO_MODE"]?.Equals("true", StringComparison.OrdinalIgnoreCase) ?? false;
    }

    /// <summary>An Indian mobile number: 10 digits starting 6-9, optionally with +91 / 0 in front.</summary>
    public static bool IsValidMobile(string? mobile)
    {
        if (string.IsNullOrWhiteSpace(mobile)) return false;
        var digits = FieldProtector.Normalise(mobile);
        return digits.Length == 10 && digits[0] is >= '6' and <= '9';
    }

    public async Task<OtpRequestResult> RequestAsync(string mobile, CancellationToken ct = default)
    {
        if (!IsValidMobile(mobile))
        {
            return new OtpRequestResult(false, 0, null, "Enter a 10-digit mobile number.");
        }

        var key = Key(mobile);
        var now = _time.GetUtcNow();

        var sends = _cache.GetOrCreate($"otp-sends:{key}", e =>
        {
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1);
            return new SendLog();
        })!;

        lock (sends)
        {
            sends.SentAt.RemoveAll(t => now - t > TimeSpan.FromHours(1));

            // The send limits protect a real SIM and a real person's inbox from SMS bombing. In
            // DEMO_MODE nothing is sent and the code is the published 123456, so they would only
            // lock the presenter out after a few rehearsals. Guessing is still limited per code.
            if (!_demoMode)
            {
                if (sends.SentAt.Count > 0 && now - sends.SentAt[^1] < ResendAfter)
                {
                    var wait = (int)Math.Ceiling((ResendAfter - (now - sends.SentAt[^1])).TotalSeconds);
                    return new OtpRequestResult(false, wait, null, "Please wait before asking for another code.");
                }
                if (sends.SentAt.Count >= MaxPerHour)
                {
                    return new OtpRequestResult(false, 3600, null, "Too many codes for this number. Try again in an hour.");
                }
                if (_sms is LogSmsProvider)
                {
                    // SMS_PROVIDER=log: a code would only ever reach the log. Refuse honestly.
                    _log.LogWarning("OTP requested for {Mobile} but SMS_PROVIDER=log cannot deliver it", _protector.Mask(mobile));
                    return new OtpRequestResult(false, 0, null,
                        "Sign-in by SMS code is not switched on yet. Ask at the Gram Panchayat office.");
                }
            }

            sends.SentAt.Add(now);
        }

        var code = _demoMode ? DemoOtp : RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

        if (!_demoMode)
        {
            var text = _templates.Render("otp", "sms_gu", new Dictionary<string, string?> { ["otp"] = code })
                       ?? $"Fariyad Setu OTP: {code}";
            var sent = await _sms.SendAsync(mobile, text, ct);
            await LogAsync(mobile, text.Replace(code, "******"), sent, ct);
            if (!sent.Success)
            {
                return new OtpRequestResult(false, 0, null, "The SMS could not be sent just now. Please try again in a minute.");
            }
        }

        _cache.Set($"otp:{key}", new Pending { CodeHash = HashCode(key, code), ExpiresAt = now + Lifetime }, Lifetime);

        // The number is masked and the code is never logged.
        _log.LogInformation("OTP issued for {Mobile}{Demo}", _protector.Mask(mobile), _demoMode ? " (DEMO_MODE fixed code)" : "");

        return new OtpRequestResult(true, (int)ResendAfter.TotalSeconds, _demoMode ? DemoOtp : null, null);
    }

    /// <summary>The OTP SMS in the notification table - with the code masked, never in clear.</summary>
    private async Task LogAsync(string mobile, string maskedText, SmsResult result, CancellationToken ct)
    {
        if (_scopes is null) return;
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FariyadSetu.Api.Data.AppDbContext>();
        var now = _time.GetUtcNow();
        db.Notifications.Add(new FariyadSetu.Api.Domain.Notification
        {
            Channel = FariyadSetu.Api.Domain.NotificationChannel.Sms,
            TemplateKey = "otp",
            BodyGu = maskedText,
            ToMasked = _protector.Mask(mobile),
            Provider = _sms.Name,
            ProviderRef = result.ProviderRef,
            Status = result.Success ? FariyadSetu.Api.Domain.NotificationStatus.Sent : FariyadSetu.Api.Domain.NotificationStatus.Failed,
            Error = result.Error,
            Attempt = 1,
            CreatedAt = now,
            SentAt = result.Success ? now : null
        });
        await db.SaveChangesAsync(ct);
    }

    public bool Verify(string mobile, string code)
    {
        if (!IsValidMobile(mobile) || string.IsNullOrWhiteSpace(code)) return false;

        var key = Key(mobile);
        if (!_cache.TryGetValue($"otp:{key}", out Pending? pending) || pending is null) return false;

        if (_time.GetUtcNow() > pending.ExpiresAt || Interlocked.Increment(ref pending.Tries) > MaxTries)
        {
            _cache.Remove($"otp:{key}");
            return false;
        }

        var ok = CryptographicOperations.FixedTimeEquals(pending.CodeHash, HashCode(key, code.Trim()));
        if (ok) _cache.Remove($"otp:{key}");   // one use only
        return ok;
    }

    // Keyed by the HMAC of the number (never the number itself), like the citizen table.
    private string Key(string mobile) => Convert.ToHexString(_protector.Hash(mobile));

    private static byte[] HashCode(string key, string code) =>
        SHA256.HashData(Encoding.UTF8.GetBytes($"{key}:{code}"));
}
