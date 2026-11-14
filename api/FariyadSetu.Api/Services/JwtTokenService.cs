using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using FariyadSetu.Api.Domain;
using Microsoft.IdentityModel.Tokens;

namespace FariyadSetu.Api.Services;

/// <summary>
/// Issues the officer bearer token.
///
/// The claims carry everything the API needs to decide what an officer may see - their role,
/// their branch and their jurisdiction - so "every officer sees only their own jurisdiction
/// and branch" (CLAUDE.md section 4) never needs a database round trip.
/// </summary>
public interface IJwtTokenService
{
    (string Token, DateTimeOffset ExpiresAt) CreateToken(Officer officer);

    /// <summary>
    /// A citizen's token, after the mobile OTP. It carries no officer claims, and the default
    /// [Authorize] policy demands officer_id (Program.cs), so it can only ever open the
    /// citizen endpoints - never an officer's queue.
    /// </summary>
    (string Token, DateTimeOffset ExpiresAt) CreateCitizenToken(Citizen citizen);
}

public partial class JwtTokenService : IJwtTokenService
{
    public const string Issuer = "fariyad-setu";
    public const string Audience = "fariyad-setu";

    public const string ClaimOfficerId = "officer_id";
    public const string ClaimBranchId = "branch_id";
    public const string ClaimJurisdictionId = "jurisdiction_id";
    public const string ClaimCitizenId = "citizen_id";

    /// <summary>Present (value "true") until the officer replaces a temporary password.</summary>
    public const string ClaimMustChangePassword = "must_change_password";

    /// <summary>Policy for the few endpoints an officer may use before changing a temporary password.</summary>
    public const string OfficerAnyStatePolicy = "officer-any-state";

    /// <summary>Policy name for the citizen app's endpoints.</summary>
    public const string CitizenPolicy = "citizen";

    /// <summary>Policy name for endpoints both officers and citizens use (speech-to-text).</summary>
    public const string AnyUserPolicy = "any-user";

    // A citizen opens the app now and then over weeks; making them sign in again each time
    // would push them back to the office counter. 30 days, renewed on every sign-in.
    private readonly TimeSpan _citizenLifetime = TimeSpan.FromDays(30);

    private readonly SymmetricSecurityKey _key;
    private readonly TimeSpan _lifetime = TimeSpan.FromHours(12);

    public JwtTokenService(string secret)
    {
        if (string.IsNullOrWhiteSpace(secret) || secret.Length < 32)
        {
            throw new InvalidOperationException(
                "JWT_SECRET in infra/.env must be at least 32 characters. Run infra\\gen-secrets.ps1.");
        }
        _key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
    }

    public static TokenValidationParameters ValidationParameters(string secret) => new()
    {
        ValidateIssuer = true,
        ValidIssuer = Issuer,
        ValidateAudience = true,
        ValidAudience = Audience,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)),
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromMinutes(1)
    };

    public (string Token, DateTimeOffset ExpiresAt) CreateToken(Officer officer)
    {
        var expires = DateTimeOffset.UtcNow.Add(_lifetime);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, officer.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(ClaimTypes.Name, officer.Code),
            new(ClaimTypes.Role, officer.Role.ToString()),
            new(ClaimOfficerId, officer.Id.ToString()),
            new(ClaimJurisdictionId, officer.JurisdictionId.ToString())
        };

        if (officer.BranchId is not null)
        {
            claims.Add(new Claim(ClaimBranchId, officer.BranchId.Value.ToString()));
        }
        if (officer.MustChangePassword)
        {
            claims.Add(new Claim(ClaimMustChangePassword, "true"));
        }

        var token = new JwtSecurityToken(
            issuer: Issuer,
            audience: Audience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: expires.UtcDateTime,
            signingCredentials: new SigningCredentials(_key, SecurityAlgorithms.HmacSha256));

        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}

public partial class JwtTokenService
{
    public (string Token, DateTimeOffset ExpiresAt) CreateCitizenToken(Citizen citizen)
    {
        var expires = DateTimeOffset.UtcNow.Add(_citizenLifetime);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, citizen.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(ClaimTypes.Role, "Citizen"),
            new(ClaimCitizenId, citizen.Id.ToString())
        };

        var token = new JwtSecurityToken(
            issuer: Issuer,
            audience: Audience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: expires.UtcDateTime,
            signingCredentials: new SigningCredentials(_key, SecurityAlgorithms.HmacSha256));

        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}

/// <summary>Reads the officer claims back off the current request.</summary>
public static class ClaimsPrincipalExtensions
{
    public static Guid? CitizenId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirst(JwtTokenService.ClaimCitizenId)?.Value, out var id) ? id : null;

    public static Guid? OfficerId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirst(JwtTokenService.ClaimOfficerId)?.Value, out var id) ? id : null;

    public static Guid? BranchId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirst(JwtTokenService.ClaimBranchId)?.Value, out var id) ? id : null;

    public static Guid? JurisdictionId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirst(JwtTokenService.ClaimJurisdictionId)?.Value, out var id) ? id : null;

    public static OfficerRole? OfficerRole(this ClaimsPrincipal user) =>
        Enum.TryParse<OfficerRole>(user.FindFirst(ClaimTypes.Role)?.Value, out var role) ? role : null;
}
