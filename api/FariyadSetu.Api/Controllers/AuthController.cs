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
    private readonly IOfficerAccountService _accounts;
    private readonly IAuditLog _audit;
    private readonly TimeProvider _time;
    private readonly ILogger<AuthController> _log;

    public AuthController(
        AppDbContext db, IPasswordHasher passwords, IJwtTokenService tokens,
        IFieldProtector protector, IOfficerAccountService accounts, IAuditLog audit, TimeProvider time, ILogger<AuthController> log)
    {
        _accounts = accounts;
        _audit = audit;
        _time = time;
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
        var email = OfficerAccountService.NormaliseEmail(username);

        var officer = await _db.Officers
            .Include(o => o.Branch)
            .Include(o => o.Jurisdiction)
            .FirstOrDefaultAsync(o =>
                (o.Code.ToUpper() == username.ToUpper() || (o.Email != null && o.Email.ToLower() == email)) && o.IsActive, ct);

        var now = _time.GetUtcNow();
        if (officer?.LockedUntil is { } until && until > now)
        {
            var minutes = (int)Math.Ceiling((until - now).TotalMinutes);
            _log.LogWarning("Login refused for {Officer}: locked", officer.Code);
            await _audit.WriteAsync(AuditActions.LoginLocked, officer, detail: "sign-in refused while locked", ct: ct);
            return StatusCode(StatusCodes.Status423Locked,
                new { error = $"Too many wrong passwords. Try again in {minutes} minutes, or ask the DDO office to unlock the account." });
        }

        // Same answer whether the officer does not exist or the password is wrong, so the
        // endpoint cannot be used to find out which officer codes are real.
        if (officer is null || !_passwords.Verify(request.Password ?? "", officer.PasswordHash))
        {
            if (officer is not null)
            {
                // The 5th wrong password in a row locks the account for 15 minutes.
                officer.FailedLogins++;
                if (officer.FailedLogins >= OfficerAccountService.MaxFailedLogins)
                {
                    officer.LockedUntil = now.Add(OfficerAccountService.LockFor);
                    officer.FailedLogins = 0;
                    _log.LogWarning("{Officer} locked after {Max} wrong passwords", officer.Code, OfficerAccountService.MaxFailedLogins);
                    await _audit.WriteAsync(AuditActions.AccountLocked, officer, detail: $"{OfficerAccountService.MaxFailedLogins} wrong passwords", ct: ct);
                }
                await _db.SaveChangesAsync(ct);
            }
            // Unknown names are logged too (truncated), so a guessing run shows up in the log.
            await _audit.WriteAsync(AuditActions.LoginFailed, officer,
                detail: officer is null ? $"unknown: {(username.Length > 40 ? username[..40] : username)}" : null, ct: ct);
            _log.LogWarning("Failed login for {Username}", username);
            return Unauthorized(new { error = "Wrong email or password." });
        }

        if (officer.FailedLogins != 0 || officer.LockedUntil is not null)
        {
            officer.FailedLogins = 0;
            officer.LockedUntil = null;
            await _db.SaveChangesAsync(ct);
        }

        var (token, expiresAt) = _tokens.CreateToken(officer);
        _log.LogInformation("{Officer} ({Role}) signed in", officer.Code, officer.Role);
        await _audit.WriteAsync(AuditActions.LoginOk, officer, ct: ct);

        return Ok(new LoginResponse(token, expiresAt, TicketMapper.ToOfficerDto(officer, _protector)));
    }

    /// <summary>
    /// The officer replaces their password - required at first sign-in, when the DDO created
    /// the account or reset the password. Answers with a fresh token without the must-change flag.
    /// </summary>
    [HttpPost("change-password")]
    [Authorize(Policy = JwtTokenService.OfficerAnyStatePolicy)]
    [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<LoginResponse>> ChangePassword(ChangePasswordRequest request, CancellationToken ct)
    {
        var officerId = User.OfficerId();
        if (officerId is null) return Unauthorized();
        try
        {
            await _accounts.ChangePasswordAsync(officerId.Value, request.CurrentPassword, request.NewPassword, ct);
        }
        catch (AccountRejectedException e)
        {
            return BadRequest(new { error = e.Message });
        }

        var officer = await _db.Officers.Include(o => o.Branch).Include(o => o.Jurisdiction).FirstAsync(o => o.Id == officerId.Value, ct);
        var (token, expiresAt) = _tokens.CreateToken(officer);
        _log.LogInformation("{Officer} changed their password", officer.Code);
        await _audit.WriteAsync(AuditActions.PasswordChanged, officer, ct: ct);
        return Ok(new LoginResponse(token, expiresAt, TicketMapper.ToOfficerDto(officer, _protector)));
    }

    /// <summary>Who the current bearer token belongs to.</summary>
    [HttpGet("me")]
    [Authorize(Policy = JwtTokenService.OfficerAnyStatePolicy)]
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
