using System.Security.Cryptography;
using System.Text.RegularExpressions;
using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Services;

/// <summary>What the DDO fills in to create an officer account (/admin/officers).</summary>
public record OfficerCreateRequest(
    string NameGu,
    string? NameEn,
    string Email,
    string? Mobile,
    string Role,
    string JurisdictionCode,
    string? BranchCode);

/// <summary>A request the rules refused; the message is shown as it is.</summary>
public class AccountRejectedException(string message, bool conflict = false) : Exception(message)
{
    /// <summary>True when the email is already in use (HTTP 409 rather than 400).</summary>
    public bool Conflict { get; } = conflict;
}

public interface IOfficerAccountService
{
    /// <summary>Creates the account with a temporary password, which is returned once and must be changed at first sign-in.</summary>
    Task<(Officer Officer, string TemporaryPassword)> CreateAsync(OfficerCreateRequest request, CancellationToken ct = default);

    /// <summary>New temporary password; also unlocks the account.</summary>
    Task<string> ResetPasswordAsync(Guid officerId, CancellationToken ct = default);

    Task SetActiveAsync(Guid officerId, bool active, CancellationToken ct = default);

    Task UnlockAsync(Guid officerId, CancellationToken ct = default);

    /// <summary>The officer's own change; clears the first-sign-in flag.</summary>
    Task ChangePasswordAsync(Guid officerId, string currentPassword, string newPassword, CancellationToken ct = default);
}

/// <summary>
/// Officer accounts, as the team's build spec (2026-11-14) asks: there is NO public sign-up.
/// The DDO creates each account from /admin/officers with name, official email, mobile, role,
/// area and branch. The officer gets a temporary password, must change it at first sign-in,
/// and five wrong passwords lock the account for 15 minutes (the DDO can unlock it).
///
/// Which role may hold which area:
///   talati          a Gram Panchayat; always the Panchayat branch (single point of contact)
///   branch_officer  a branch, at a level that branch works at (district / taluka)
///   tdo             a taluka, no branch
///   ddo             the district, no branch
///   operator        the district or a taluka, no branch
/// Admin and external-organisation accounts stay in data/masters/officers.csv.
/// </summary>
public partial class OfficerAccountService : IOfficerAccountService
{
    public const int MinPasswordLength = 8;
    public const int MaxFailedLogins = 5;
    public static readonly TimeSpan LockFor = TimeSpan.FromMinutes(15);

    /// <summary>The roles the DDO may create, with the jurisdiction levels each may hold.</summary>
    public static readonly IReadOnlyDictionary<string, (OfficerRole Role, JurisdictionLevel[] Levels, bool NeedsBranch)> Roles =
        new Dictionary<string, (OfficerRole, JurisdictionLevel[], bool)>
        {
            ["talati"] = (OfficerRole.Talati, new[] { JurisdictionLevel.GramPanchayat }, false),
            ["branch_officer"] = (OfficerRole.BranchOfficer, new[] { JurisdictionLevel.District, JurisdictionLevel.Taluka }, true),
            ["tdo"] = (OfficerRole.Tdo, new[] { JurisdictionLevel.Taluka }, false),
            ["ddo"] = (OfficerRole.Ddo, new[] { JurisdictionLevel.District }, false),
            ["operator"] = (OfficerRole.Operator, new[] { JurisdictionLevel.District, JurisdictionLevel.Taluka }, false),
        };

    private readonly AppDbContext _db;
    private readonly IPasswordHasher _passwords;
    private readonly IFieldProtector _protector;
    private readonly TimeProvider _time;

    public OfficerAccountService(AppDbContext db, IPasswordHasher passwords, IFieldProtector protector, TimeProvider time)
    {
        _db = db;
        _passwords = passwords;
        _protector = protector;
        _time = time;
    }

    public static string NormaliseEmail(string? email) => (email ?? "").Trim().ToLowerInvariant();

    /// <summary>Null when the password is acceptable, otherwise why not.</summary>
    public static string? PasswordProblem(string? password, string? email)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength)
            return $"The password needs at least {MinPasswordLength} characters.";
        if (password.Length > 128) return "The password is too long.";
        if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit))
            return "The password needs at least one letter and one number.";
        if (!string.IsNullOrEmpty(email) &&
            (string.Equals(password, email, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(password, email.Split('@')[0], StringComparison.OrdinalIgnoreCase)))
            return "The password must not be your email address.";
        return null;
    }

    /// <summary>10 characters, letters and digits, no look-alikes (0/O, 1/l/I).</summary>
    public static string NewTemporaryPassword()
    {
        const string letters = "abcdefghjkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ";
        const string digits = "23456789";
        const string all = letters + digits;
        var chars = new char[10];
        chars[0] = letters[RandomNumberGenerator.GetInt32(letters.Length)];
        chars[1] = digits[RandomNumberGenerator.GetInt32(digits.Length)];
        for (var i = 2; i < chars.Length; i++) chars[i] = all[RandomNumberGenerator.GetInt32(all.Length)];
        RandomNumberGenerator.Shuffle(chars.AsSpan());
        return new string(chars);
    }

    public async Task<(Officer Officer, string TemporaryPassword)> CreateAsync(OfficerCreateRequest r, CancellationToken ct = default)
    {
        var nameGu = (r.NameGu ?? "").Trim();
        if (nameGu.Length is < 2 or > 120) throw new AccountRejectedException("Write the officer's name (2 to 120 letters).");
        var nameEn = string.IsNullOrWhiteSpace(r.NameEn) ? nameGu : r.NameEn.Trim();
        if (nameEn.Length > 120) throw new AccountRejectedException("The English name is too long.");

        var email = NormaliseEmail(r.Email);
        if (email.Length > 200 || !EmailPattern().IsMatch(email))
            throw new AccountRejectedException("Write a valid official email address, for example name@gujarat.gov.in.");

        string? mobile = null;
        if (!string.IsNullOrWhiteSpace(r.Mobile))
        {
            if (!OtpService.IsValidMobile(r.Mobile)) throw new AccountRejectedException("Write a 10-digit mobile number, or leave it empty.");
            mobile = r.Mobile;
        }

        if (!Roles.TryGetValue((r.Role ?? "").Trim().ToLowerInvariant(), out var role))
            throw new AccountRejectedException("Choose a role: talati, branch officer, TDO, DDO or operator.");

        var jurisdiction = await _db.Jurisdictions.FirstOrDefaultAsync(j => j.Code == r.JurisdictionCode, ct)
            ?? throw new AccountRejectedException("Choose the district, taluka or Gram Panchayat.");
        if (!role.Levels.Contains(jurisdiction.Level))
            throw new AccountRejectedException($"A {r.Role} works at {string.Join(" or ", role.Levels)} level, not at {jurisdiction.Level}.");

        Branch? branch = null;
        if (role.Role == OfficerRole.Talati)
        {
            // Like the seeded talatis: the Panchayat branch, the GP's single point of contact.
            branch = await _db.Branches.FirstOrDefaultAsync(b => b.Code == "panchayat", ct);
        }
        else if (role.NeedsBranch)
        {
            branch = await _db.Branches.FirstOrDefaultAsync(b => b.Code == r.BranchCode, ct)
                ?? throw new AccountRejectedException("Choose the branch.");
            if (branch.IsExternal) throw new AccountRejectedException("Outside organisations are not officer accounts.");
            if (!branch.Levels.Split('|').Contains(jurisdiction.Level.ToString()))
                throw new AccountRejectedException($"{branch.NameEn} does not work at {jurisdiction.Level} level.");
        }

        if (await _db.Officers.AnyAsync(o => o.Email != null && o.Email.ToLower() == email, ct))
            throw new AccountRejectedException("An account with this email already exists.", conflict: true);

        var temporary = NewTemporaryPassword();
        var officer = new Officer
        {
            Code = await NewCodeAsync(role.Role, ct),
            NameGu = nameGu,
            NameEn = nameEn,
            Role = role.Role,
            BranchId = branch?.Id,
            JurisdictionId = jurisdiction.Id,
            Email = email,
            PasswordHash = _passwords.Hash(temporary),
            MustChangePassword = true,
            IsSample = false,
            IsActive = true,
        };
        if (mobile is not null)
        {
            var p = _protector.Protect(mobile);
            officer.MobileEnc = p.Cipher;
            officer.MobileHash = p.Hash;
            officer.MobileLast4 = p.Last4;
        }

        _db.Officers.Add(officer);
        await _db.SaveChangesAsync(ct);

        officer.Branch = branch;
        officer.Jurisdiction = jurisdiction;
        return (officer, temporary);
    }

    public async Task<string> ResetPasswordAsync(Guid officerId, CancellationToken ct = default)
    {
        var o = await FindAsync(officerId, ct);
        var temporary = NewTemporaryPassword();
        o.PasswordHash = _passwords.Hash(temporary);
        o.MustChangePassword = true;
        o.FailedLogins = 0;
        o.LockedUntil = null;
        await _db.SaveChangesAsync(ct);
        return temporary;
    }

    public async Task SetActiveAsync(Guid officerId, bool active, CancellationToken ct = default)
    {
        var o = await FindAsync(officerId, ct);
        if (!active && o.Role is OfficerRole.Admin)
            throw new AccountRejectedException("The admin account cannot be disabled here.");
        o.IsActive = active;
        await _db.SaveChangesAsync(ct);
    }

    public async Task UnlockAsync(Guid officerId, CancellationToken ct = default)
    {
        var o = await FindAsync(officerId, ct);
        o.FailedLogins = 0;
        o.LockedUntil = null;
        await _db.SaveChangesAsync(ct);
    }

    public async Task ChangePasswordAsync(Guid officerId, string currentPassword, string newPassword, CancellationToken ct = default)
    {
        var o = await FindAsync(officerId, ct);
        if (!_passwords.Verify(currentPassword ?? "", o.PasswordHash))
            throw new AccountRejectedException("The current password is wrong.");
        if (PasswordProblem(newPassword, o.Email) is { } problem) throw new AccountRejectedException(problem);
        if (newPassword == currentPassword) throw new AccountRejectedException("Choose a new password, different from the current one.");

        o.PasswordHash = _passwords.Hash(newPassword);
        o.MustChangePassword = false;
        o.PasswordChangedAt = _time.GetUtcNow();
        await _db.SaveChangesAsync(ct);
    }

    private async Task<Officer> FindAsync(Guid id, CancellationToken ct) =>
        await _db.Officers.FirstOrDefaultAsync(o => o.Id == id, ct)
        ?? throw new AccountRejectedException("No such officer.");

    /// <summary>A short unique code like TDO-7K3QX2: officers sign in with their email; the code is for lists and logs.</summary>
    private async Task<string> NewCodeAsync(OfficerRole role, CancellationToken ct)
    {
        var prefix = role switch
        {
            OfficerRole.Talati => "TAL",
            OfficerRole.BranchOfficer => "BO",
            OfficerRole.Tdo => "TDO",
            OfficerRole.Ddo => "DDO",
            _ => "OP",
        };
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var code = prefix + "-" + new string(Enumerable.Range(0, 6)
                .Select(_ => alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)]).ToArray());
            if (!await _db.Officers.AnyAsync(o => o.Code == code, ct)) return code;
        }
        throw new InvalidOperationException("Could not find a free officer code.");
    }

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailPattern();
}
