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
    private readonly SampleTicketSeeder _sample;
    private readonly TimeProvider _time;
    private readonly bool _demoMode;

    public DemoController(AppDbContext db, IDemoService demo, SampleTicketSeeder sample, TimeProvider time, IConfiguration config)
    {
        _db = db;
        _demo = demo;
        _sample = sample;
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
    /// Back to a clean, rehearsable state: every ticket, citizen and message is deleted, the
    /// masters are re-seeded from /data, and - unless sampleTickets is 0 - the dashboard's
    /// 60 days of SAMPLE history is generated again, so every rehearsal starts the same.
    /// </summary>
    [HttpPost("reset")]
    [ProducesResponseType(typeof(DemoResetResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DemoResetResultDto>> Reset([FromQuery] int sampleTickets = 300, CancellationToken ct = default)
    {
        if (!_demoMode) return NotFound();
        if (sampleTickets is < 0 or > 2000) return BadRequest(new { error = "sampleTickets must be between 0 and 2000." });

        var result = await _demo.ResetAsync(ct);
        var sample = sampleTickets > 0 ? await _sample.SeedAsync(sampleTickets, ct) : null;

        return Ok(new DemoResetResultDto(
            result.Tickets, result.Citizens, result.Events,
            sample is null
                ? "Demo data cleared and masters re-seeded. The next complaint will be number 00001."
                : $"Demo data cleared; {sample.Created} SAMPLE complaints regenerated over 60 days ({sample.Seconds}s, " +
                  $"{sample.Failed} failed steps, classified by {sample.Engine}). " +
                  $"The next complaint will be number {sample.Created + 1:D5}."));
    }

    /// <summary>
    /// The live "SMS and push log" of the demo panel (CLAUDE.md section 8, screen 8): every
    /// message the system sent or tried to send, newest first. Numbers are masked; OTP codes
    /// were masked before they were ever stored.
    /// </summary>
    [HttpGet("notifications")]
    [ProducesResponseType(typeof(IReadOnlyList<DemoNotificationDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DemoNotificationDto>>> Notifications(
        [FromQuery] int take = 40, [FromQuery] bool includeChat = false, CancellationToken ct = default)
    {
        if (!_demoMode) return NotFound();
        take = Math.Clamp(take, 1, 200);

        var rows = await _db.Notifications.AsNoTracking()
            .Where(n => includeChat || n.Channel != Domain.NotificationChannel.Chat)
            .OrderByDescending(n => n.CreatedAt)
            .Take(take)
            .Select(n => new
            {
                n.Id, n.CreatedAt, n.SentAt, n.Channel, n.TemplateKey, n.BodyGu, n.BodyEn, n.ToMasked,
                n.Provider, n.Status, n.Attempt, n.Error, n.OfficerId,
                TicketNo = n.Ticket != null ? n.Ticket.TicketNo : null
            })
            .ToListAsync(ct);

        return Ok(rows.Select(n => new DemoNotificationDto(
            n.Id, n.CreatedAt, n.SentAt, n.Channel.ToString(), n.TemplateKey, n.BodyGu, n.BodyEn, n.ToMasked,
            n.Provider, n.Status.ToString(), n.Attempt, n.Error, n.TicketNo,
            n.OfficerId is null ? "citizen" : "officer",
            n.Channel == Domain.NotificationChannel.Sms ? NotificationService.SmsSegments(n.BodyGu ?? n.BodyEn ?? "") : null)).ToList());
    }

    /// <summary>Adds SAMPLE history without clearing anything. For filling an empty database.</summary>
    [HttpPost("seed-sample")]
    [ProducesResponseType(typeof(SampleSeedResult), StatusCodes.Status200OK)]
    public async Task<ActionResult<SampleSeedResult>> SeedSample([FromQuery] int count = 300, CancellationToken ct = default)
    {
        if (!_demoMode) return NotFound();
        if (count is < 1 or > 2000) return BadRequest(new { error = "count must be between 1 and 2000." });
        return Ok(await _sample.SeedAsync(count, ct));
    }
}
