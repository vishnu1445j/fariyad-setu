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
    private readonly ITicketDetailLoader _details;
    private readonly IJurisdictionScope _scope;

    public TicketsController(
        AppDbContext db, ITicketService tickets, ITicketDetailLoader details, IJurisdictionScope scope)
    {
        _db = db;
        _tickets = tickets;
        _details = details;
        _scope = scope;
    }

    /// <summary>
    /// File a complaint. Give a SubCategoryCode and it is classified, routed and assigned
    /// straight away; leave it out and the AI service classifies it - routed at confidence
    /// 0.75 or above, otherwise into the operator triage queue.
    /// </summary>
    // Officers only (the operator console). Citizens file through /api/citizen/tickets, signed
    // in by OTP - an open endpoint here would let anyone file in anyone's mobile number.
    [HttpPost]
    [Authorize]
    [ProducesResponseType(typeof(TicketDetailDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<TicketDetailDto>> Create(CreateTicketDto dto, CancellationToken ct)
    {
        var ticket = await _tickets.CreateAsync(
            new CreateTicketRequest(
                dto.Text.Trim(), dto.Mobile, dto.CitizenNameGu, dto.VillageCode, dto.VillageId,
                dto.SubCategoryCode, dto.Channel, dto.SwagatRef),
            ct);

        return CreatedAtAction(nameof(GetByNumber), new { ticketNo = ticket.TicketNo }, await _details.LoadAsync(ticket.Id, ct));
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

    /// <summary>
    /// Full ticket detail for an officer, including the AI prediction, the timeline and the
    /// attachments. 404 - not 403 - for a ticket outside the officer's jurisdiction, so the
    /// endpoint cannot be used to discover which ticket ids exist.
    /// </summary>
    [HttpGet("{id:guid}")]
    [Authorize]
    [ProducesResponseType(typeof(TicketDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TicketDetailDto>> GetById(Guid id, CancellationToken ct)
    {
        var officer = await CurrentOfficerAsync(ct);
        if (officer is null) return Unauthorized();
        if (!await _scope.CanSeeAsync(id, officer, ct)) return NotFound();

        return Ok(await _details.LoadAsync(id, ct));
    }

    /// <summary>
    /// Everything an officer does to a ticket: start, ask_info, citizen_replied, forward,
    /// resolve, close, reopen, reroute, remark. An illegal move answers 409.
    /// </summary>
    [HttpPost("{id:guid}/actions")]
    [Authorize]
    [ProducesResponseType(typeof(TicketDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TicketDetailDto>> Act(Guid id, TicketActionDto dto, CancellationToken ct)
    {
        var officer = await CurrentOfficerAsync(ct);
        if (officer is null) return Unauthorized();
        if (!await _scope.CanSeeAsync(id, officer, ct)) return NotFound();

        await _tickets.ApplyActionAsync(
            id, officer,
            new TicketActionRequest(dto.Action, dto.Note, dto.BranchCode, dto.Question, dto.Remark), ct);

        return Ok(await _details.LoadAsync(id, ct));
    }

    /// <summary>
    /// Citizen feedback after the work is reported done. A thumbs down inside the 7-day
    /// window reopens the ticket with the same SLA.
    /// </summary>
    // An officer recording feedback the citizen gave by phone. The citizen's own 👍 / 👎 goes
    // through /api/citizen/tickets/{no}/feedback, which checks the ticket is theirs.
    [HttpPost("{id:guid}/feedback")]
    [Authorize]
    [ProducesResponseType(typeof(TicketDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<TicketDetailDto>> Feedback(Guid id, FeedbackDto dto, CancellationToken ct)
    {
        await _tickets.AddFeedbackAsync(id, dto.IsSatisfied, dto.Rating, dto.Comment, ct);
        return Ok(await _details.LoadAsync(id, ct));
    }

    private async Task<Officer?> CurrentOfficerAsync(CancellationToken ct)
    {
        var id = User.OfficerId();
        return id is null ? null : await _db.Officers.FirstOrDefaultAsync(o => o.Id == id.Value, ct);
    }
}
