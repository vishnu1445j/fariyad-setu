using System.Security.Cryptography;
using System.Text.RegularExpressions;
using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Services;

/// <summary>What an officer fills in on the sign-up page.</summary>
public record OfficerSignupRequest(
    string NameGu,
    string? NameEn,
    string Email,
    string Password,
    string? Mobile,
    string Role,
    string JurisdictionCode,
    string? BranchCode);

/// <summary>A sign-up the rules refused; the message is shown to the officer as it is.</summary>
public class SignupRejectedException(string message, bool conflict = false) : Exception(message)
{
    /// <summary>True when the email is already in use (HTTP 409 rather than 400).</summary>
    public bool Conflict { get; } = conflict;
}

public interface IOfficerSignupService
{
    Task<Officer> SignUpAsync(OfficerSignupRequest request, CancellationToken ct = default);
}

/// <summary>
/// Officer self sign-up with email + password (decided 2026-11-14): the officer picks their
/// own role, jurisdiction and branch and can work at once - there is no approval step and no
/// email is sent. The rules below only make sure the choice is one that exists:
///
///   talati          a Gram Panchayat; always the Panchayat branch (single point of contact)
///   branch_officer  a branch, at a jurisdiction level that branch works at (district / taluka)
///   tdo             a taluka, no branch
///   ddo             the district, no branch
///   operator        the district or a taluka, no branch
///
/// Admin and external-organisation accounts cannot be self-created: admin edits the rules
/// tables for everyone. Real (non-sample) officers are preferred by routing over the sample
/// officer holding the same desk - see RoutingEngine.FindOfficerAsync.
/// </summary>
public partial class OfficerSignupService : IOfficerSignupService
{
    public const int MinPasswordLength = 8;

    /// <summary>The roles a person may pick on the sign-up page, with the jurisdiction levels each may hold.</summary>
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

    public OfficerSignupService(AppDbContext db, IPasswordHasher passwords, IFieldProtector protector)
    {
        _db = db;
        _passwords = passwords;
        _protector = protector;
    }

    public static string NormaliseEmail(string? email) => (email ?? "").Trim().ToLowerInvariant();

    /// <summary>Null when the password is acceptable, otherwise why not (English; the page shows its own Gujarati hint).</summary>
    public static string? PasswordProblem(string? password, string email)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength)
            return $"The password needs at least {MinPasswordLength} characters.";
        if (password.Length > 128) return "The password is too long.";
        if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit))
            return "The password needs at least one letter and one number.";
        if (string.Equals(password, email, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(password, email.Split('@')[0], StringComparison.OrdinalIgnoreCase))
            return "The password must not be your email address.";
        return null;
    }

    public async Task<Officer> SignUpAsync(OfficerSignupRequest r, CancellationToken ct = default)
    {
        var nameGu = (r.NameGu ?? "").Trim();
        if (nameGu.Length is < 2 or > 120) throw new SignupRejectedException("Write your name (2 to 120 letters).");
        var nameEn = string.IsNullOrWhiteSpace(r.NameEn) ? nameGu : r.NameEn.Trim();
        if (nameEn.Length > 120) throw new SignupRejectedException("The English name is too long.");

        var email = NormaliseEmail(r.Email);
        if (email.Length > 200 || !EmailPattern().IsMatch(email))
            throw new SignupRejectedException("Write a valid email address, for example name@gujarat.gov.in.");

        if (PasswordProblem(r.Password, email) is { } problem) throw new SignupRejectedException(problem);

        string? mobile = null;
        if (!string.IsNullOrWhiteSpace(r.Mobile))
        {
            if (!OtpService.IsValidMobile(r.Mobile)) throw new SignupRejectedException("Write a 10-digit mobile number, or leave it empty.");
            mobile = r.Mobile;
        }

        if (!Roles.TryGetValue((r.Role ?? "").Trim().ToLowerInvariant(), out var role))
            throw new SignupRejectedException("Choose a role: talati, branch officer, TDO, DDO or operator.");

        var jurisdiction = await _db.Jurisdictions.FirstOrDefaultAsync(j => j.Code == r.JurisdictionCode, ct)
            ?? throw new SignupRejectedException("Choose your district, taluka or Gram Panchayat.");
        if (!role.Levels.Contains(jurisdiction.Level))
            throw new SignupRejectedException($"A {r.Role} works at {string.Join(" or ", role.Levels)} level, not at {jurisdiction.Level}.");

        Branch? branch = null;
        if (role.Role == OfficerRole.Talati)
        {
            // Like the seeded talatis: the Panchayat branch, the GP's single point of contact.
            branch = await _db.Branches.FirstOrDefaultAsync(b => b.Code == "panchayat", ct);
        }
        else if (role.NeedsBranch)
        {
            branch = await _db.Branches.FirstOrDefaultAsync(b => b.Code == r.BranchCode, ct)
                ?? throw new SignupRejectedException("Choose your branch.");
            if (branch.IsExternal) throw new SignupRejectedException("Outside organisations are added by the admin, not by sign-up.");
            if (!branch.Levels.Split('|').Contains(jurisdiction.Level.ToString()))
                throw new SignupRejectedException($"{branch.NameEn} does not work at {jurisdiction.Level} level.");
        }

        if (await _db.Officers.AnyAsync(o => o.Email != null && o.Email.ToLower() == email, ct))
            throw new SignupRejectedException("An account with this email already exists. Sign in instead.", conflict: true);

        var officer = new Officer
        {
            Code = await NewCodeAsync(role.Role, ct),
            NameGu = nameGu,
            NameEn = nameEn,
            Role = role.Role,
            BranchId = branch?.Id,
            JurisdictionId = jurisdiction.Id,
            Email = email,
            PasswordHash = _passwords.Hash(r.Password!),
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
        return officer;
    }

    /// <summary>A short unique code like TDO-7K3QX2: officers sign in with their email, the code is for lists and logs.</summary>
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
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";   // no 0/O or 1/I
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
