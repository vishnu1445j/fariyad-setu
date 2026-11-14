using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Controllers;

/// <summary>One line of the DDO's audit page: an account action or a complaint action.</summary>
public record AuditRowDto(
    DateTimeOffset At, string Kind, string Action, string? Actor, string? Target, string? TicketNo, string? Detail);

/// <summary>
/// The DDO's audit log (team build spec, section 6): sign-ins and account actions from
/// audit_log, merged with the key complaint actions from ticket_event - re-routing, status
/// changes, escalation, resolution and reopening. Newest first. No citizen data.
/// </summary>
[ApiController]
[Route("api/admin/audit")]
[Authorize(Roles = "Ddo,Admin")]
[Produces("application/json")]
public class AdminAuditController : ControllerBase
{
    private static readonly TicketEventType[] KeyTicketEvents =
    {
        TicketEventType.Rerouted, TicketEventType.StatusChanged, TicketEventType.Escalated,
        TicketEventType.Resolved, TicketEventType.Reopened, TicketEventType.Forwarded,
    };

    private readonly AppDbContext _db;

    public AdminAuditController(AppDbContext db) => _db = db;

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<AuditRowDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AuditRowDto>>> Get([FromQuery] int limit = 200, CancellationToken ct = default)
    {
        limit = Math.Clamp(limit, 1, 1000);

        var accounts = await _db.AuditLogs.AsNoTracking()
            .OrderByDescending(a => a.CreatedAt).Take(limit)
            .Select(a => new AuditRowDto(a.CreatedAt, "account", a.Action, a.ActorCode, a.TargetCode, null, a.Detail))
            .ToListAsync(ct);

        var tickets = await _db.TicketEvents.AsNoTracking()
            .Where(e => KeyTicketEvents.Contains(e.Type))
            .OrderByDescending(e => e.CreatedAt).Take(limit)
            .Select(e => new
            {
                e.CreatedAt, e.Type, e.FromStatus, e.ToStatus, e.ActorKind,
                Actor = e.ActorOfficer != null ? e.ActorOfficer.Code : null,
                e.Ticket.TicketNo, e.Note,
            })
            .ToListAsync(ct);

        var rows = accounts.Concat(tickets.Select(e => new AuditRowDto(
                e.CreatedAt, "ticket", e.Type.ToString(),
                e.Actor ?? e.ActorKind.ToString(),
                e.FromStatus is null && e.ToStatus is null ? null : $"{e.FromStatus} → {e.ToStatus}",
                e.TicketNo,
                e.Note is { Length: > 200 } n ? n[..200] : e.Note)))
            .OrderByDescending(r => r.At).Take(limit).ToList();

        return Ok(rows);
    }
}
