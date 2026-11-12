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
    private readonly ILogger<AuthController> _log;

    public AuthController(
        AppDbContext db, IPasswordHasher passwords, IJwtTokenService tokens,
        IFieldProtector protector, ILogger<AuthController> log)
    {
        _db = db;
        _passwords = passwords;
        _tokens = tokens;
        _protector = protector;
        _log = log;
    }

    /// <summary>
    /// Officer login. The username is the officer code from data/masters/officers.csv
    /// (for example DDO_BTD or TDO_BOT) or their email address.
    /// Every seeded sample officer shares the demo password.
    /// </summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest request, CancellationToken ct)
    {
        var username = request.Username?.Trim() ?? "";

        var officer = await _db.Officers
            .Include(o => o.Branch)
            .Include(o => o.Jurisdiction)
            .FirstOrDefaultAsync(o =>
                (o.Code.ToUpper() == username.ToUpper() || o.Email == username) && o.IsActive, ct);

        // Same answer whether the officer does not exist or the password is wrong, so the
        // endpoint cannot be used to find out which officer codes are real.
        if (officer is null || !_passwords.Verify(request.Password ?? "", officer.PasswordHash))
        {
            _log.LogWarning("Failed login for {Username}", username);
            return Unauthorized(new { error = "Wrong username or password." });
        }

        var (token, expiresAt) = _tokens.CreateToken(officer);
        _log.LogInformation("{Officer} ({Role}) signed in", officer.Code, officer.Role);

        return Ok(new LoginResponse(token, expiresAt, TicketMapper.ToOfficerDto(officer, _protector)));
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
