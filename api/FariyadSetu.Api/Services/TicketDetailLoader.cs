using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Dtos;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Services;

/// <summary>
/// Builds the full ticket view an officer sees: the ticket, its timeline, the AI's prediction,
/// its attachments. One place, so every endpoint that returns a ticket returns the same shape.
/// </summary>
public interface ITicketDetailLoader
{
    Task<TicketDetailDto> LoadAsync(Guid ticketId, CancellationToken ct = default);
}

public class TicketDetailLoader : ITicketDetailLoader
{
    private readonly AppDbContext _db;
    private readonly IFieldProtector _protector;
    private readonly TimeProvider _time;

    public TicketDetailLoader(AppDbContext db, IFieldProtector protector, TimeProvider time)
    {
        _db = db;
        _protector = protector;
        _time = time;
    }

    public async Task<TicketDetailDto> LoadAsync(Guid ticketId, CancellationToken ct = default)
    {
        var ticket = await _db.Tickets
            .AsNoTracking()
            .Include(t => t.Citizen)
            .Include(t => t.SubCategory).ThenInclude(s => s!.Category)
            .Include(t => t.Village)
            .Include(t => t.AssignedBranch)
            .Include(t => t.AssignedOfficer)
            .FirstOrDefaultAsync(t => t.Id == ticketId, ct)
            ?? throw new NotFoundException($"Ticket {ticketId} not found.");

        var events = await _db.TicketEvents.AsNoTracking()
            .Include(e => e.ActorOfficer)
            .Where(e => e.TicketId == ticketId)
            .OrderBy(e => e.CreatedAt)
            .ToListAsync(ct);

        var prediction = await _db.AiPredictions.AsNoTracking()
            .Where(p => p.TicketId == ticketId)
            .OrderByDescending(p => p.CreatedAt)
            .FirstOrDefaultAsync(ct);

        var attachments = await _db.Attachments.AsNoTracking()
            .Where(a => a.TicketId == ticketId)
            .OrderBy(a => a.CreatedAt)
            .Select(a => new AttachmentDto(a.Id, a.Kind.ToString(), a.FileName, a.ContentType, a.SizeBytes, a.CreatedAt))
            .ToListAsync(ct);

        string? duplicateOf = null;
        if (ticket.DuplicateOfId is not null)
        {
            duplicateOf = await _db.Tickets.AsNoTracking()
                .Where(t => t.Id == ticket.DuplicateOfId.Value)
                .Select(t => t.TicketNo)
                .FirstOrDefaultAsync(ct);
        }

        var dto = TicketMapper.ToDetail(ticket, events, prediction, duplicateOf, _time.GetUtcNow(), _protector);
        return dto with
        {
            Attachments = attachments,
            Labels = TicketMapper.LabelsOf(ticket),
            Location = ticket.GpsLat is { } lat && ticket.GpsLng is { } lng ? new GeoPointDto(lat, lng, ticket.GpsAccuracyM) : null
        };
    }
}
