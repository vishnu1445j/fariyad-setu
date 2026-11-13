using FariyadSetu.Api.Data;
using FariyadSetu.Api.Dtos;
using FariyadSetu.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Controllers;

/// <summary>
/// The demo panel's buttons (CLAUDE.md section 8, screen 8). Every route here answers 404
/// unless DEMO_MODE=true in infra/.env, and needs a signed-in officer even then.
/// </summary>
[ApiController]
[Route("demo")]
[Authorize]
[Produces("application/json")]
public class DemoController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IDemoService _demo;
    private readonly TimeProvider _time;
    private readonly bool _demoMode;

    public DemoController(AppDbContext db, IDemoService demo, TimeProvider time, IConfiguration config)
    {
        _db = db;
        _demo = demo;
        _time = time;
        _demoMode = config["DEMO_MODE"]?.Equals("true", StringComparison.OrdinalIgnoreCase) ?? false;
    }

    /// <summary>
    /// Ages a ticket so the escalation ladder can be shown in seconds instead of days.
    /// Percent 50 = reminder, 80 = warning (amber), 100 = breach (red, L1 to the TDO);
    /// Percent 100 with WorkingDaysPastDeadline 3 = L2 to the DDO.
    /// The real escalation check runs immediately afterwards - nothing is simulated.
    /// </summary>
    [HttpPost("fast-forward")]
    [ProducesResponseType(typeof(FastForwardResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FastForwardResultDto>> FastForward(FastForwardDto dto, CancellationToken ct)
    {
        if (!_demoMode) return NotFound();

        Guid? ticketId = dto.TicketId;
        if (ticketId is null && !string.IsNullOrWhiteSpace(dto.TicketNo))
        {
            ticketId = await _db.Tickets
                .Where(t => t.TicketNo == dto.TicketNo)
                .Select(t => (Guid?)t.Id)
                .FirstOrDefaultAsync(ct);

            if (ticketId is null) return NotFound(new { error = $"No complaint with number {dto.TicketNo}." });
        }
        if (ticketId is null)
        {
            return BadRequest(new { error = "Give a ticketId or a ticketNo." });
        }

        var result = await _demo.FastForwardAsync(ticketId.Value, dto.Percent, dto.WorkingDaysPastDeadline, ct);

        var newEvents = await _db.TicketEvents.AsNoTracking()
            .Include(e => e.ActorOfficer)
            .Where(e => e.TicketId == ticketId.Value && e.CreatedAt >= result.Since)
            .OrderBy(e => e.CreatedAt)
            .ToListAsync(ct);

        var t = result.Ticket;
        var now = _time.GetUtcNow();

        return Ok(new FastForwardResultDto(
            t.TicketNo,
            t.Status.ToString(),
            t.SlaStage.ToString(),
            t.EscalationLevel,
            TicketMapper.PercentUsed(t, now),
            TicketMapper.DueState(t, now),
            t.DueAt,
            t.NextCheckAt,
            result.Steps.Select(s => s.Stage.ToString()).ToList(),
            newEvents.Select(TicketMapper.ToEvent).ToList()));
    }

    /// <summary>
    /// Back to a clean, rehearsable state: every ticket, citizen and message is deleted,
    /// numbering restarts at 00001 and the masters are re-seeded from /data.
    /// </summary>
    [HttpPost("reset")]
    [ProducesResponseType(typeof(DemoResetResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DemoResetResultDto>> Reset(CancellationToken ct)
    {
        if (!_demoMode) return NotFound();

        var result = await _demo.ResetAsync(ct);

        return Ok(new DemoResetResultDto(
            result.Tickets, result.Citizens, result.Events,
            "Demo data cleared and masters re-seeded. The next complaint will be number 00001."));
    }
}
