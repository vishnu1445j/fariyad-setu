using System.Security.Cryptography;
using System.Text;

namespace FariyadSetu.Api.Services;

/// <summary>
/// Column-level protection for citizen and officer mobile numbers (CLAUDE.md section 5).
///
/// Three pieces are stored for one number:
///   <c>mobile_enc</c>   AES-GCM ciphertext - the only copy of the real number
///   <c>mobile_hash</c>  keyed HMAC - lets us find a returning citizen without decrypting every row
///   <c>mobile_last4</c> last 4 digits in the clear, so screens can show XXXXXX1234 cheaply
///
/// The encryption key comes from ENCRYPTION_KEY in infra/.env and is never written anywhere.
/// </summary>
public interface IFieldProtector
{
    ProtectedValue Protect(string plain);
    string Unprotect(byte[] cipher);
    byte[] Hash(string plain);

    /// <summary>"9876543210" -> "XXXXXX3210". Safe to put in any API response or log.</summary>
    string Mask(string plain);

    /// <summary>Masks from the stored last 4 digits, without touching the ciphertext.</summary>
    string MaskFromLast4(string? last4);
}

public record ProtectedValue(byte[] Cipher, byte[] Hash, string Last4);

public class FieldProtector : IFieldProtector
{
    private const int NonceSize = 12;   // AES-GCM standard
    private const int TagSize = 16;

    private readonly byte[] _key;

    public FieldProtector(string base64Key)
    {
        if (string.IsNullOrWhiteSpace(base64Key))
        {
            throw new InvalidOperationException(
                "ENCRYPTION_KEY is empty in infra/.env. Run infra\\gen-secrets.ps1.");
        }

        byte[] key;
        try
        {
            key = Convert.FromBase64String(base64Key);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException("ENCRYPTION_KEY in infra/.env is not valid base64.");
        }

        if (key.Length != 32)
        {
            throw new InvalidOperationException(
                $"ENCRYPTION_KEY must decode to 32 bytes for AES-256, got {key.Length}. Run infra\\gen-secrets.ps1.");
        }

        _key = key;
    }

    public ProtectedValue Protect(string plain)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(plain);
        var normalised = Normalise(plain);
        return new ProtectedValue(Encrypt(normalised), Hash(normalised), Last4(normalised));
    }

    private byte[] Encrypt(string plain)
    {
        var plainBytes = Encoding.UTF8.GetBytes(plain);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var cipher = new byte[plainBytes.Length];
        var tag = new byte[TagSize];

        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, plainBytes, cipher, tag);

        // Layout: nonce | tag | ciphertext
        var result = new byte[NonceSize + TagSize + cipher.Length];
        nonce.CopyTo(result, 0);
        tag.CopyTo(result, NonceSize);
        cipher.CopyTo(result, NonceSize + TagSize);
        return result;
    }

    public string Unprotect(byte[] stored)
    {
        if (stored.Length < NonceSize + TagSize)
        {
            throw new CryptographicException("Stored value is too short to be AES-GCM output.");
        }

        var nonce = stored.AsSpan(0, NonceSize);
        var tag = stored.AsSpan(NonceSize, TagSize);
        var cipher = stored.AsSpan(NonceSize + TagSize);
        var plain = new byte[cipher.Length];

        using var aes = new AesGcm(_key, TagSize);
        aes.Decrypt(nonce, cipher, tag, plain);
        return Encoding.UTF8.GetString(plain);
    }

    /// <summary>Keyed so the hash cannot be brute-forced from a stolen database alone -
    /// there are only 10^10 Indian mobile numbers, which a plain SHA-256 would not survive.</summary>
    public byte[] Hash(string plain)
    {
        using var hmac = new HMACSHA256(_key);
        return hmac.ComputeHash(Encoding.UTF8.GetBytes(Normalise(plain)));
    }

    public string Mask(string plain) => MaskFromLast4(Last4(Normalise(plain)));

    public string MaskFromLast4(string? last4)
    {
        if (string.IsNullOrEmpty(last4)) return "XXXXXXXXXX";
        return new string('X', Math.Max(0, 10 - last4.Length)) + last4;
    }

    /// <summary>Strips spaces, dashes and a +91 / 0 prefix so the same person always hashes the same.</summary>
    public static string Normalise(string mobile)
    {
        var digits = new string(mobile.Where(char.IsDigit).ToArray());
        if (digits.Length == 12 && digits.StartsWith("91", StringComparison.Ordinal)) digits = digits[2..];
        if (digits.Length == 11 && digits.StartsWith('0')) digits = digits[1..];
        return digits;
    }

    private static string Last4(string digits) =>
        digits.Length <= 4 ? digits : digits[^4..];
}
