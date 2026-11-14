using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Services;

/// <summary>What duplicate detection found for one new ticket.</summary>
public record DuplicateResult(
    Guid? ParentId,
    double? Score,
    float[]? Embedding,
    string? Model,
    int CandidatesCompared)
{
    public static readonly DuplicateResult None = new(null, null, null, null, 0);
}

public interface IDuplicateDetector
{
    Task<DuplicateResult> FindAsync(Ticket ticket, CancellationToken ct = default);
}

/// <summary>
/// The duplicate rule from CLAUDE.md section 6, split between the two services:
///
///   here (SQL)    same village + same sub-category + filed in the last 30 days, still open,
///                 and not itself a duplicate - that leaves a handful of rows at most
///   AI service    cosine similarity on the stored real[] embeddings, threshold 0.85
///
/// There is no pgvector, so the database never compares vectors; it only narrows the list.
/// The AI service also returns the new complaint's own embedding, stored so that the NEXT
/// complaint can be compared with this one.
///
/// If the AI service is down, the ticket is filed normally and simply not checked - a missed
/// duplicate is an inconvenience; a complaint that cannot be filed is a failure.
/// </summary>
public class DuplicateDetector : IDuplicateDetector
{
    public const int WindowDays = 30;
    private const int MaxCandidates = 50;

    private readonly AppDbContext _db;
    private readonly IAiClient _ai;
    private readonly ILogger<DuplicateDetector> _log;

    public DuplicateDetector(AppDbContext db, IAiClient ai, ILogger<DuplicateDetector> log)
    {
        _db = db;
        _ai = ai;
        _log = log;
    }

    public async Task<DuplicateResult> FindAsync(Ticket ticket, CancellationToken ct = default)
    {
        if (ticket.VillageId is null || ticket.SubCategoryId is null)
        {
            return DuplicateResult.None;     // the pre-filter needs both
        }

        var since = ticket.CreatedAt.AddDays(-WindowDays);

        var candidates = await _db.Tickets.AsNoTracking()
            .Where(t => t.Id != ticket.Id
                        && t.VillageId == ticket.VillageId
                        && t.SubCategoryId == ticket.SubCategoryId
                        && t.CreatedAt >= since
                        // Only an EARLIER complaint can be the original. Without this, a ticket
                        // filed with a past date (sample data, a SWAGAT import) could be linked
                        // to one that did not exist yet when it was filed.
                        && t.CreatedAt <= ticket.CreatedAt
                        && t.DuplicateOfId == null                 // link to the original, not to a copy
                        && t.Status != TicketStatus.Resolved
                        && t.Status != TicketStatus.Closed)
            .OrderByDescending(t => t.CreatedAt)
            .Take(MaxCandidates)
            .Select(t => new { t.Id, Text = t.TextGu ?? t.TextOriginal })
            .ToListAsync(ct);

        var ids = candidates.Select(c => c.Id).ToList();
        var stored = await _db.TicketEmbeddings.AsNoTracking()
            .Where(e => ids.Contains(e.TicketId))
            .ToDictionaryAsync(e => e.TicketId, ct);

        var request = candidates.Select(c => stored.TryGetValue(c.Id, out var e)
                ? new AiSimilarCandidate(c.Id.ToString(), e.Embedding, e.Model, c.Text)
                : new AiSimilarCandidate(c.Id.ToString(), null, null, c.Text))
            .ToList();

        AiSimilarResponse response;
        try
        {
            response = await _ai.SimilarAsync(ticket.TextGu ?? ticket.TextOriginal, request, ct);
        }
        catch (AiUnavailableException ex)
        {
            _log.LogWarning("Duplicate check skipped for {TicketNo}: {Error}", ticket.TicketNo, ex.Message);
            return DuplicateResult.None;
        }

        var best = response.Matches.Where(m => m.IsDuplicate).MaxBy(m => m.Score);
        Guid? parentId = best is not null && Guid.TryParse(best.TicketId, out var id) ? id : null;

        if (parentId is not null)
        {
            _log.LogInformation("{TicketNo} looks like a duplicate (cosine {Score:0.000}) of ticket {Parent}",
                ticket.TicketNo, best!.Score, parentId);
        }

        return new DuplicateResult(parentId, best?.Score, response.Embedding, response.Model, response.Compared);
    }
}
