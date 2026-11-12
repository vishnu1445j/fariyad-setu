using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Dtos;
using FariyadSetu.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Controllers;

[ApiController]
[Route("api/tickets")]
[Produces("application/json")]
public class TicketsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITicketService _tickets;
    private readonly IFieldProtector _protector;
    private readonly TimeProvider _time;

    public TicketsController(
        AppDbContext db, ITicketService tickets, IFieldProtector protector, TimeProvider time)
    {
        _db = db;
        _tickets = tickets;
        _protector = protector;
        _time = time;
    }

    /// <summary>
    /// File a complaint. Give a SubCategoryCode and it is classified, routed and assigned
    /// straight away; leave it out and the ticket lands in the operator triage queue.
    /// </summary>
    [HttpPost]
    [AllowAnonymous]
    [ProducesResponseType(typeof(TicketDetailDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<TicketDetailDto>> Create(CreateTicketDto dto, CancellationToken ct)
    {
        var ticket = await _tickets.CreateAsync(
            new CreateTicketRequest(
                dto.Text.Trim(), dto.Mobile, dto.CitizenNameGu, dto.VillageCode, dto.VillageId,
                dto.SubCategoryCode, dto.Channel, dto.SwagatRef),
            ct);

        var detail = await LoadDetailAsync(ticket.Id, ct);
        return CreatedAtAction(nameof(GetByNumber), new { ticketNo = ticket.TicketNo }, detail);
    }

    /// <summary>
    /// Public status lookup for the citizen status page. Contains no personal data at all -
    /// not the citizen name, not even a masked mobile number.
    /// </summary>
    [HttpGet("{ticketNo}/status")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(PublicTicketStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PublicTicketStatusDto>> GetByNumber(string ticketNo, CancellationToken ct)
    {
        if (!TicketNumber.IsValid(ticketNo))
        {
            return BadRequest(new { error = "A ticket number looks like BTD-26-00412." });
        }

        var ticket = await _db.Tickets
            .AsNoTracking()
            .Include(t => t.SubCategory).ThenInclude(s => s!.Category)
            .Include(t => t.Village)
            .FirstOrDefaultAsync(t => t.TicketNo == ticketNo, ct);

        if (ticket is null) return NotFound(new { error = $"No complaint with number {ticketNo}." });

        var events = await _db.TicketEvents.AsNoTracking()
            .Where(e => e.TicketId == ticket.Id)
            .OrderBy(e => e.CreatedAt)
            .ToListAsync(ct);

        return Ok(TicketMapper.ToPublicStatus(ticket, events));
    }

    /// <summary>Full ticket detail for an officer, including the AI prediction and the timeline.</summary>
    [HttpGet("{id:guid}")]
    [Authorize]
    [ProducesResponseType(typeof(TicketDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TicketDetailDto>> GetById(Guid id, CancellationToken ct) =>
        Ok(await LoadDetailAsync(id, ct));

    /// <summary>
    /// Everything an officer does to a ticket: start, ask_info, citizen_replied, forward,
    /// resolve, close, reopen, reroute, remark. An illegal move answers 409.
    /// </summary>
    [HttpPost("{id:guid}/actions")]
    [Authorize]
    [ProducesResponseType(typeof(TicketDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TicketDetailDto>> Act(Guid id, TicketActionDto dto, CancellationToken ct)
    {
        var officer = await CurrentOfficerAsync(ct);
        if (officer is null) return Unauthorized();

        await _tickets.ApplyActionAsync(
            id, officer,
            new TicketActionRequest(dto.Action, dto.Note, dto.BranchCode, dto.Question, dto.Remark), ct);

        return Ok(await LoadDetailAsync(id, ct));
    }

    /// <summary>
    /// Citizen feedback after the work is reported done. A thumbs down inside the 7-day
    /// window reopens the ticket with the same SLA.
    /// </summary>
    [HttpPost("{id:guid}/feedback")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(TicketDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<TicketDetailDto>> Feedback(Guid id, FeedbackDto dto, CancellationToken ct)
    {
        await _tickets.AddFeedbackAsync(id, dto.IsSatisfied, dto.Rating, dto.Comment, ct);
        return Ok(await LoadDetailAsync(id, ct));
    }

    private async Task<Officer?> CurrentOfficerAsync(CancellationToken ct)
    {
        var id = User.OfficerId();
        return id is null ? null : await _db.Officers.FirstOrDefaultAsync(o => o.Id == id.Value, ct);
    }

    private async Task<TicketDetailDto> LoadDetailAsync(Guid id, CancellationToken ct)
    {
        var ticket = await _db.Tickets
            .AsNoTracking()
            .Include(t => t.Citizen)
            .Include(t => t.SubCategory).ThenInclude(s => s!.Category)
            .Include(t => t.Village)
            .Include(t => t.AssignedBranch)
            .Include(t => t.AssignedOfficer)
            .FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw new NotFoundException($"Ticket {id} not found.");

        var events = await _db.TicketEvents.AsNoTracking()
            .Include(e => e.ActorOfficer)
            .Where(e => e.TicketId == id)
            .OrderBy(e => e.CreatedAt)
            .ToListAsync(ct);

        var prediction = await _db.AiPredictions.AsNoTracking()
            .Where(p => p.TicketId == id)
            .OrderByDescending(p => p.CreatedAt)
            .FirstOrDefaultAsync(ct);

        string? duplicateOf = null;
        if (ticket.DuplicateOfId is not null)
        {
            duplicateOf = await _db.Tickets.AsNoTracking()
                .Where(t => t.Id == ticket.DuplicateOfId.Value)
                .Select(t => t.TicketNo)
                .FirstOrDefaultAsync(ct);
        }

        return TicketMapper.ToDetail(ticket, events, prediction, duplicateOf, _time.GetUtcNow(), _protector);
    }
}
