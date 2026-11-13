using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Dtos;
using FariyadSetu.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Controllers;

[ApiController]
[Route("api/officer")]
[Authorize]
[Produces("application/json")]
public class OfficerController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IJurisdictionScope _scope;
    private readonly IFieldProtector _protector;
    private readonly TimeProvider _time;

    public OfficerController(
        AppDbContext db, IJurisdictionScope scope, IFieldProtector protector, TimeProvider time)
    {
        _db = db;
        _scope = scope;
        _protector = protector;
        _time = time;
    }

    /// <summary>
    /// The officer queue. Scoped automatically: a branch officer sees their own work, a TDO
    /// their whole taluka, the DDO the district. Sorted worst-first - overdue at the top,
    /// then by deadline.
    /// </summary>
    /// <param name="status">Filter by status, e.g. Assigned.</param>
    /// <param name="dueState">green, amber, red or done.</param>
    /// <param name="priority">P1, P2 or P3.</param>
    /// <param name="includeClosed">Closed and resolved tickets are hidden unless this is true.</param>
    /// <param name="limit">Maximum rows to return, 1 to 500.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet("tickets")]
    [ProducesResponseType(typeof(IReadOnlyList<TicketListItemDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<TicketListItemDto>>> Queue(
        [FromQuery] TicketStatus? status,
        [FromQuery] string? dueState,
        [FromQuery] Priority? priority,
        [FromQuery] bool includeClosed = false,
        [FromQuery] int limit = 100,
        CancellationToken ct = default)
    {
        var officerId = User.OfficerId();
        if (officerId is null) return Unauthorized();

        var officer = await _db.Officers.FirstOrDefaultAsync(o => o.Id == officerId.Value, ct);
        if (officer is null) return Unauthorized();

        var query = _db.Tickets
            .AsNoTracking()
            .Include(t => t.Citizen)
            .Include(t => t.SubCategory).ThenInclude(s => s!.Category)
            .Include(t => t.Village)
            .Include(t => t.AssignedBranch)
            .Include(t => t.AssignedOfficer)
            .AsQueryable();

        query = await _scope.VisibleTicketsAsync(query, officer, ct);

        if (status is not null) query = query.Where(t => t.Status == status.Value);
        if (priority is not null) query = query.Where(t => t.Priority == priority.Value);

        if (!includeClosed && status is null)
        {
            query = query.Where(t => t.Status != TicketStatus.Closed && t.Status != TicketStatus.Resolved);
        }

        var tickets = await query
            .OrderBy(t => t.DueAt == null)      // tickets with a deadline first
            .ThenBy(t => t.DueAt)
            .ThenBy(t => t.Priority)
            .Take(Math.Clamp(limit, 1, 500))
            .ToListAsync(ct);

        var now = _time.GetUtcNow();
        var items = tickets.Select(t => TicketMapper.ToListItem(t, now, _protector));

        // The colour depends on "now", so it is computed after the query, not inside it.
        if (!string.IsNullOrWhiteSpace(dueState))
        {
            items = items.Where(i => string.Equals(i.DueState, dueState, StringComparison.OrdinalIgnoreCase));
        }

        return Ok(items.ToList());
    }
}
