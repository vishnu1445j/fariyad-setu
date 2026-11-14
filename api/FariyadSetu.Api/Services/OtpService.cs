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
/// DEMO_MODE: the code is always 123456 and nothing is sent. Otherwise a random code is made,
/// and it goes out as an SMS once Step 8 adds the SMS provider; until then the citizen cannot
/// sign in outside demo mode, and the answer says so instead of pretending it was sent.
/// </summary>
public interface IOtpService
{
    OtpRequestResult Request(string mobile);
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

    public OtpService(IMemoryCache cache, IFieldProtector protector, TimeProvider time, IConfiguration config, ILogger<OtpService> log)
    {
        _cache = cache;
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

    public OtpRequestResult Request(string mobile)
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

            if (sends.SentAt.Count > 0 && now - sends.SentAt[^1] < ResendAfter)
            {
                var wait = (int)Math.Ceiling((ResendAfter - (now - sends.SentAt[^1])).TotalSeconds);
                return new OtpRequestResult(false, wait, null, "Please wait before asking for another code.");
            }
            if (sends.SentAt.Count >= MaxPerHour)
            {
                return new OtpRequestResult(false, 3600, null, "Too many codes for this number. Try again in an hour.");
            }

            if (!_demoMode)
            {
                // No SMS provider yet (Step 8). Refuse honestly rather than "send" into the void.
                _log.LogWarning("OTP requested for {Mobile} but no SMS provider is configured (Step 8)",
                    _protector.Mask(mobile));
                return new OtpRequestResult(false, 0, null,
                    "Sign-in by SMS code is not switched on yet. Ask at the Gram Panchayat office.");
            }

            sends.SentAt.Add(now);
        }

        var code = _demoMode ? DemoOtp : RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        _cache.Set($"otp:{key}", new Pending { CodeHash = HashCode(key, code), ExpiresAt = now + Lifetime }, Lifetime);

        // The number is masked and the code is never logged.
        _log.LogInformation("OTP issued for {Mobile}{Demo}", _protector.Mask(mobile), _demoMode ? " (DEMO_MODE fixed code)" : "");

        return new OtpRequestResult(true, (int)ResendAfter.TotalSeconds, _demoMode ? DemoOtp : null, null);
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
