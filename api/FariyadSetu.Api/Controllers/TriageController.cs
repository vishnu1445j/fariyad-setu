using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Dtos;
using FariyadSetu.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Controllers;

/// <summary>
/// The operator triage queue: complaints the classifier was not confident enough about
/// (below 0.75), or that arrived with no village. A human decides, and the ticket is then
/// routed by exactly the same engine as an automatic one.
/// </summary>
[ApiController]
[Route("api/triage")]
[Authorize]
[Produces("application/json")]
public class TriageController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITicketService _tickets;
    private readonly IFieldProtector _protector;
    private readonly TimeProvider _time;

    public TriageController(AppDbContext db, ITicketService tickets, IFieldProtector protector, TimeProvider time)
    {
        _db = db;
        _tickets = tickets;
        _protector = protector;
        _time = time;
    }

    /// <summary>Tickets waiting for a human to decide the subject, oldest first.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<TicketListItemDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<TicketListItemDto>>> Pending(
        [FromQuery] int limit = 100, CancellationToken ct = default)
    {
        var tickets = await _db.Tickets
            .AsNoTracking()
            .Include(t => t.Citizen)
            .Include(t => t.SubCategory).ThenInclude(s => s!.Category)
            .Include(t => t.Village)
            .Where(t => t.Status == TicketStatus.Triage || t.Status == TicketStatus.New)
            .OrderBy(t => t.CreatedAt)
            .Take(Math.Clamp(limit, 1, 500))
            .ToListAsync(ct);

        var now = _time.GetUtcNow();
        return Ok(tickets.Select(t => TicketMapper.ToListItem(t, now, _protector)).ToList());
    }

    /// <summary>
    /// The operator picks the sub-category. The ticket is then routed and assigned, and the
    /// decision is recorded in the timeline as theirs, not the system's.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(TicketListItemDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TicketListItemDto>> Decide(TriageDecisionDto dto, CancellationToken ct)
    {
        var officerId = User.OfficerId();
        if (officerId is null) return Unauthorized();

        var officer = await _db.Officers.FirstOrDefaultAsync(o => o.Id == officerId.Value, ct);
        if (officer is null) return Unauthorized();

        await _tickets.TriageAsync(dto.TicketId, dto.SubCategoryCode, officer, ct);

        var ticket = await _db.Tickets
            .AsNoTracking()
            .Include(t => t.Citizen)
            .Include(t => t.SubCategory).ThenInclude(s => s!.Category)
            .Include(t => t.Village)
            .Include(t => t.AssignedBranch)
            .FirstAsync(t => t.Id == dto.TicketId, ct);

        return Ok(TicketMapper.ToListItem(ticket, _time.GetUtcNow(), _protector));
    }
}
