using System.Security.Cryptography;
using FariyadSetu.Api.Services;

namespace FariyadSetu.Tests;

/// <summary>
/// Mobile numbers are encrypted at column level and masked in every response
/// (CLAUDE.md section 5). These tests hold that line.
/// </summary>
public class FieldProtectorTests
{
    private static FieldProtector Protector(byte seed = 1) =>
        new(Convert.ToBase64String(Enumerable.Repeat(seed, 32).ToArray()));

    [Fact]
    public void Encrypts_and_decrypts_a_mobile_number()
    {
        var p = Protector();
        var stored = p.Protect("9876543210");

        Assert.Equal("9876543210", p.Unprotect(stored.Cipher));
        Assert.Equal("3210", stored.Last4);
    }

    [Fact]
    public void The_ciphertext_never_contains_the_number_in_the_clear()
    {
        var p = Protector();
        var stored = p.Protect("9876543210");

        var asText = System.Text.Encoding.UTF8.GetString(stored.Cipher);
        Assert.DoesNotContain("9876543210", asText, StringComparison.Ordinal);
        Assert.DoesNotContain("987654", asText, StringComparison.Ordinal);
    }

    [Fact]
    public void The_same_number_encrypts_differently_every_time()
    {
        var p = Protector();

        var a = p.Protect("9876543210");
        var b = p.Protect("9876543210");

        // Different nonce each time, so a database dump does not reveal who shares a number...
        Assert.NotEqual(Convert.ToBase64String(a.Cipher), Convert.ToBase64String(b.Cipher));
        // ...but the keyed hash still matches, which is how a returning citizen is found.
        Assert.Equal(Convert.ToBase64String(a.Hash), Convert.ToBase64String(b.Hash));
    }

    [Fact]
    public void Hashes_are_useless_without_the_key()
    {
        var mine = Protector(1).Hash("9876543210");
        var theirs = Protector(2).Hash("9876543210");

        Assert.NotEqual(Convert.ToBase64String(mine), Convert.ToBase64String(theirs));
    }

    [Fact]
    public void A_wrong_key_cannot_decrypt()
    {
        var stored = Protector(1).Protect("9876543210");
        Assert.Throws<AuthenticationTagMismatchException>(() => Protector(2).Unprotect(stored.Cipher));
    }

    [Fact]
    public void Tampering_with_the_ciphertext_is_detected()
    {
        var p = Protector();
        var stored = p.Protect("9876543210");

        stored.Cipher[^1] ^= 0xFF;

        Assert.Throws<AuthenticationTagMismatchException>(() => p.Unprotect(stored.Cipher));
    }

    [Theory]
    [InlineData("9876543210", "XXXXXX3210")]
    [InlineData("+91 98765 43210", "XXXXXX3210")]
    [InlineData("09876543210", "XXXXXX3210")]
    [InlineData("98765-43210", "XXXXXX3210")]
    public void Masks_to_the_last_four_digits(string input, string expected)
    {
        Assert.Equal(expected, Protector().Mask(input));
    }

    [Theory]
    [InlineData("+91 98765 43210")]
    [InlineData("09876543210")]
    [InlineData("98765 43210")]
    [InlineData("9876543210")]
    public void The_same_person_is_recognised_however_they_type_their_number(string written)
    {
        var p = Protector();
        var canonical = p.Hash("9876543210");

        Assert.Equal(Convert.ToBase64String(canonical), Convert.ToBase64String(p.Hash(written)));
    }

    [Fact]
    public void MaskFromLast4_works_without_the_ciphertext()
    {
        var p = Protector();
        Assert.Equal("XXXXXX3210", p.MaskFromLast4("3210"));
        Assert.Equal("XXXXXXXXXX", p.MaskFromLast4(null));
        Assert.Equal("XXXXXXXXXX", p.MaskFromLast4(""));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-base64!!")]
    [InlineData("c2hvcnQ=")]      // decodes to 5 bytes, not 32
    public void Refuses_to_start_with_a_bad_key(string key)
    {
        Assert.Throws<InvalidOperationException>(() => new FieldProtector(key));
    }
}
