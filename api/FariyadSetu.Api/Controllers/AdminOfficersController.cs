using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Dtos;
using FariyadSetu.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Controllers;

/// <summary>
/// Officer accounts, managed by the DDO (team build spec, 2026-11-14): there is no public
/// officer sign-up. The DDO creates an account with a temporary password, can disable or
/// re-enable it, reset the password and unlock it after five wrong passwords.
/// </summary>
[ApiController]
[Route("api/admin/officers")]
[Authorize(Roles = "Ddo,Admin")]
[Produces("application/json")]
public class AdminOfficersController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IOfficerAccountService _accounts;
    private readonly IFieldProtector _protector;
    private readonly IAuditLog _audit;
    private readonly ILogger<AdminOfficersController> _log;

    public AdminOfficersController(AppDbContext db, IOfficerAccountService accounts, IFieldProtector protector,
        IAuditLog audit, ILogger<AdminOfficersController> log)
    {
        _db = db;
        _accounts = accounts;
        _protector = protector;
        _audit = audit;
        _log = log;
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<OfficerAdminRowDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<OfficerAdminRowDto>>> List(CancellationToken ct)
    {
        var rows = await _db.Officers.AsNoTracking()
            .Include(o => o.Branch).Include(o => o.Jurisdiction)
            .Where(o => o.Role != OfficerRole.ExternalContact)
            .OrderBy(o => o.IsSample).ThenBy(o => o.Role).ThenBy(o => o.Code)
            .ToListAsync(ct);
        return Ok(rows.Select(o => TicketMapper.ToAdminRow(o, _protector)).ToList());
    }

    /// <summary>The choices on the create form.</summary>
    [HttpGet("options")]
    [ProducesResponseType(typeof(OfficerFormOptionsDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<OfficerFormOptionsDto>> Options(CancellationToken ct)
    {
        var names = new Dictionary<string, (string Gu, string En)>
        {
            ["talati"] = ("તલાટી કમ મંત્રી", "Talati"),
            ["branch_officer"] = ("શાખા અધિકારી", "Branch officer"),
            ["tdo"] = ("તાલુકા વિકાસ અધિકારી (TDO)", "Taluka Development Officer (TDO)"),
            ["ddo"] = ("જિલ્લા વિકાસ અધિકારી (DDO)", "District Development Officer (DDO)"),
            ["operator"] = ("ઓપરેટર / ઇનવર્ડ ક્લાર્ક", "Operator / inward clerk"),
        };
        var roles = OfficerAccountService.Roles.Select(r => new OfficerRoleOptionDto(
            r.Key, names[r.Key].Gu, names[r.Key].En,
            r.Value.Levels.Select(l => l.ToString()).ToList(), r.Value.NeedsBranch)).ToList();

        var jurisdictions = await _db.Jurisdictions.AsNoTracking()
            .Where(j => j.Level != JurisdictionLevel.Village)
            .Include(j => j.Parent)
            .OrderBy(j => j.Level).ThenBy(j => j.NameEn)
            .ToListAsync(ct);
        var branches = await _db.Branches.AsNoTracking()
            .Where(b => !b.IsExternal).OrderBy(b => b.NameEn).ToListAsync(ct);

        return Ok(new OfficerFormOptionsDto(
            roles,
            jurisdictions.Select(j => new JurisdictionOptionDto(
                j.Code, j.Level.ToString(), j.NameGu, j.NameEn, j.Parent?.Code, j.IsSample)).ToList(),
            branches.Select(b => new BranchOptionDto(
                b.Code, b.NameGu, b.NameEn, b.Levels.Split('|', StringSplitOptions.RemoveEmptyEntries))).ToList()));
    }

    /// <summary>Create an account. The temporary password is in this answer only - it is never stored in the clear.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(OfficerCreatedDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OfficerCreatedDto>> Create(OfficerCreateRequest request, CancellationToken ct)
    {
        try
        {
            var (officer, temporary) = await _accounts.CreateAsync(request, ct);
            _log.LogInformation("{Actor} created officer {Officer} ({Role})", User.Identity?.Name, officer.Code, officer.Role);
            await _audit.WriteAsync(AuditActions.OfficerCreated, await MeAsync(ct), officer, $"{officer.Role}, {officer.Jurisdiction.Code}", ct);
            return StatusCode(StatusCodes.Status201Created,
                new OfficerCreatedDto(TicketMapper.ToAdminRow(officer, _protector), temporary));
        }
        catch (AccountRejectedException e)
        {
            return e.Conflict ? Conflict(new { error = e.Message }) : BadRequest(new { error = e.Message });
        }
    }

    [HttpPost("{id:guid}/reset-password")]
    [ProducesResponseType(typeof(TemporaryPasswordDto), StatusCodes.Status200OK)]
    public Task<ActionResult> ResetPassword(Guid id, CancellationToken ct) => Run(id, AuditActions.PasswordReset, ct, async () =>
        Ok(new TemporaryPasswordDto(await _accounts.ResetPasswordAsync(id, ct))));

    [HttpPost("{id:guid}/disable")]
    public Task<ActionResult> Disable(Guid id, CancellationToken ct) => Run(id, AuditActions.OfficerDisabled, ct, async () =>
    {
        if (id == User.OfficerId()) return BadRequest(new { error = "You cannot disable your own account." });
        await _accounts.SetActiveAsync(id, false, ct);
        return NoContent();
    });

    [HttpPost("{id:guid}/enable")]
    public Task<ActionResult> Enable(Guid id, CancellationToken ct) => Run(id, AuditActions.OfficerEnabled, ct, async () =>
    {
        await _accounts.SetActiveAsync(id, true, ct);
        return NoContent();
    });

    [HttpPost("{id:guid}/unlock")]
    public Task<ActionResult> Unlock(Guid id, CancellationToken ct) => Run(id, AuditActions.OfficerUnlocked, ct, async () =>
    {
        await _accounts.UnlockAsync(id, ct);
        return NoContent();
    });

    private async Task<ActionResult> Run(Guid id, string action, CancellationToken ct, Func<Task<ActionResult>> work)
    {
        try
        {
            var result = await work();
            if (result is NoContentResult or OkObjectResult)
            {
                _log.LogInformation("{Actor} {Action} officer {Id}", User.Identity?.Name, action, id);
                var target = await _db.Officers.FirstOrDefaultAsync(o => o.Id == id, ct);
                await _audit.WriteAsync(action, await MeAsync(ct), target, ct: ct);
            }
            return result;
        }
        catch (AccountRejectedException e)
        {
            return BadRequest(new { error = e.Message });
        }
    }

    private async Task<Officer?> MeAsync(CancellationToken ct)
    {
        var me = User.OfficerId();
        return me is null ? null : await _db.Officers.FirstOrDefaultAsync(o => o.Id == me, ct);
    }
}
