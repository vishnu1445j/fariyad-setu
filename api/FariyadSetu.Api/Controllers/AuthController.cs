using FariyadSetu.Api.Data;
using FariyadSetu.Api.Dtos;
using FariyadSetu.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Controllers;

[ApiController]
[Route("api/auth")]
[Produces("application/json")]
public class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IPasswordHasher _passwords;
    private readonly IJwtTokenService _tokens;
    private readonly IFieldProtector _protector;
    private readonly IOfficerSignupService _signup;
    private readonly ILogger<AuthController> _log;

    public AuthController(
        AppDbContext db, IPasswordHasher passwords, IJwtTokenService tokens,
        IFieldProtector protector, IOfficerSignupService signup, ILogger<AuthController> log)
    {
        _signup = signup;
        _db = db;
        _passwords = passwords;
        _tokens = tokens;
        _protector = protector;
        _log = log;
    }

    /// <summary>
    /// Officer login with email + password. The officer code (for example DDO_BTD, from
    /// data/masters/officers.csv) also works, for the seeded sample officers, who all share
    /// the demo password.
    /// </summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest request, CancellationToken ct)
    {
        var username = request.Username?.Trim() ?? "";
        var email = OfficerSignupService.NormaliseEmail(username);

        var officer = await _db.Officers
            .Include(o => o.Branch)
            .Include(o => o.Jurisdiction)
            .FirstOrDefaultAsync(o =>
                (o.Code.ToUpper() == username.ToUpper() || (o.Email != null && o.Email.ToLower() == email)) && o.IsActive, ct);

        // Same answer whether the officer does not exist or the password is wrong, so the
        // endpoint cannot be used to find out which officer codes are real.
        if (officer is null || !_passwords.Verify(request.Password ?? "", officer.PasswordHash))
        {
            _log.LogWarning("Failed login for {Username}", username);
            return Unauthorized(new { error = "Wrong email or password." });
        }

        var (token, expiresAt) = _tokens.CreateToken(officer);
        _log.LogInformation("{Officer} ({Role}) signed in", officer.Code, officer.Role);

        return Ok(new LoginResponse(token, expiresAt, TicketMapper.ToOfficerDto(officer, _protector)));
    }

    /// <summary>The choices for the sign-up page. Public: master data only, no people.</summary>
    [HttpGet("signup-options")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(SignupOptionsDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<SignupOptionsDto>> SignupOptions(CancellationToken ct)
    {
        var names = new Dictionary<string, (string Gu, string En)>
        {
            ["talati"] = ("તલાટી કમ મંત્રી", "Talati"),
            ["branch_officer"] = ("શાખા અધિકારી", "Branch officer"),
            ["tdo"] = ("તાલુકા વિકાસ અધિકારી (TDO)", "Taluka Development Officer (TDO)"),
            ["ddo"] = ("જિલ્લા વિકાસ અધિકારી (DDO)", "District Development Officer (DDO)"),
            ["operator"] = ("ઓપરેટર / ઇનવર્ડ ક્લાર્ક", "Operator / inward clerk"),
        };
        var roles = OfficerSignupService.Roles.Select(r => new SignupRoleDto(
            r.Key, names[r.Key].Gu, names[r.Key].En,
            r.Value.Levels.Select(l => l.ToString()).ToList(), r.Value.NeedsBranch)).ToList();

        var jurisdictions = await _db.Jurisdictions.AsNoTracking()
            .Where(j => j.Level != Domain.JurisdictionLevel.Village)
            .Include(j => j.Parent)
            .OrderBy(j => j.Level).ThenBy(j => j.NameEn)
            .ToListAsync(ct);
        var branches = await _db.Branches.AsNoTracking()
            .Where(b => !b.IsExternal).OrderBy(b => b.NameEn).ToListAsync(ct);

        return Ok(new SignupOptionsDto(
            roles,
            jurisdictions.Select(j => new SignupJurisdictionDto(
                j.Code, j.Level.ToString(), j.NameGu, j.NameEn, j.Parent?.Code, j.IsSample)).ToList(),
            branches.Select(b => new SignupBranchDto(
                b.Code, b.NameGu, b.NameEn, b.Levels.Split('|', StringSplitOptions.RemoveEmptyEntries))).ToList(),
            OfficerSignupService.MinPasswordLength));
    }

    /// <summary>
    /// Officer sign-up with email + password. The officer picks their own role, jurisdiction
    /// and branch; there is no approval step (decided 2026-11-14). Signs them in at once.
    /// </summary>
    [HttpPost("signup")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<LoginResponse>> SignUp(OfficerSignupRequest request, CancellationToken ct)
    {
        try
        {
            var officer = await _signup.SignUpAsync(request, ct);
            var (token, expiresAt) = _tokens.CreateToken(officer);
            _log.LogInformation("New officer {Officer} ({Role}) signed up", officer.Code, officer.Role);
            return StatusCode(StatusCodes.Status201Created,
                new LoginResponse(token, expiresAt, TicketMapper.ToOfficerDto(officer, _protector)));
        }
        catch (SignupRejectedException e)
        {
            return e.Conflict ? Conflict(new { error = e.Message }) : BadRequest(new { error = e.Message });
        }
    }

    /// <summary>Who the current bearer token belongs to.</summary>
    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(typeof(OfficerDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<OfficerDto>> Me(CancellationToken ct)
    {
        var officerId = User.OfficerId();
        if (officerId is null) return Unauthorized();

        var officer = await _db.Officers
            .Include(o => o.Branch)
            .Include(o => o.Jurisdiction)
            .FirstOrDefaultAsync(o => o.Id == officerId.Value, ct);

        return officer is null ? Unauthorized() : Ok(TicketMapper.ToOfficerDto(officer, _protector));
    }
}
