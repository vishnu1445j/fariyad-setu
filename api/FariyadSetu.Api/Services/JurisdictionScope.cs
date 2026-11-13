using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Services;

/// <summary>
/// Works out which tickets an officer is allowed to see.
///
/// CLAUDE.md section 4: "Every officer sees only their own jurisdiction and branch." A TDO
/// sees their whole taluka, the DDO the whole district, a branch officer or Talati only
/// their own work.
/// </summary>
public interface IJurisdictionScope
{
    /// <summary>Every jurisdiction at or below the given one.</summary>
    Task<HashSet<Guid>> DescendantsOfAsync(Guid jurisdictionId, CancellationToken ct = default);

    /// <summary>Narrows a ticket query to what this officer may see.</summary>
    Task<IQueryable<Ticket>> VisibleTicketsAsync(IQueryable<Ticket> query, Officer officer, CancellationToken ct = default);

    /// <summary>May this officer open (and act on) this one ticket? Same rule as the queue.</summary>
    Task<bool> CanSeeAsync(Guid ticketId, Officer officer, CancellationToken ct = default);
}

public class JurisdictionScope : IJurisdictionScope
{
    /// <summary>Just the shape of the tree - 41 rows today, a few thousand with real data.</summary>
    private readonly record struct Node(Guid Id, Guid? ParentId);

    private readonly AppDbContext _db;
    private List<Node>? _tree;

    public JurisdictionScope(AppDbContext db) => _db = db;

    public async Task<HashSet<Guid>> DescendantsOfAsync(Guid jurisdictionId, CancellationToken ct = default)
    {
        var tree = await LoadTreeAsync(ct);

        var byParent = tree
            .Where(n => n.ParentId is not null)
            .GroupBy(n => n.ParentId!.Value)
            .ToDictionary(g => g.Key, g => g.Select(n => n.Id).ToList());

        var result = new HashSet<Guid> { jurisdictionId };
        var queue = new Queue<Guid>();
        queue.Enqueue(jurisdictionId);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (!byParent.TryGetValue(current, out var children)) continue;

            foreach (var child in children)
            {
                if (result.Add(child)) queue.Enqueue(child);
            }
        }
        return result;
    }

    public async Task<IQueryable<Ticket>> VisibleTicketsAsync(
        IQueryable<Ticket> query, Officer officer, CancellationToken ct = default)
    {
        switch (officer.Role)
        {
            // The whole district, whatever branch.
            case OfficerRole.Ddo:
            case OfficerRole.Admin:
                return query;

            // Their taluka and everything under it.
            case OfficerRole.Tdo:
            {
                var ids = await DescendantsOfAsync(officer.JurisdictionId, ct);
                return query.Where(t => t.AssignedJurisdictionId != null && ids.Contains(t.AssignedJurisdictionId.Value));
            }

            // Inward clerks work the triage queue for their own jurisdiction.
            case OfficerRole.Operator:
            {
                var ids = await DescendantsOfAsync(officer.JurisdictionId, ct);
                return query.Where(t =>
                    t.Status == TicketStatus.Triage ||
                    t.Status == TicketStatus.New ||
                    (t.AssignedJurisdictionId != null && ids.Contains(t.AssignedJurisdictionId.Value)));
            }

            // Branch officers, Talatis and external contacts: their own work only.
            default:
            {
                var ids = await DescendantsOfAsync(officer.JurisdictionId, ct);
                return query.Where(t =>
                    t.AssignedOfficerId == officer.Id ||
                    (t.AssignedBranchId == officer.BranchId &&
                     t.AssignedJurisdictionId != null && ids.Contains(t.AssignedJurisdictionId.Value)));
            }
        }
    }

    public async Task<bool> CanSeeAsync(Guid ticketId, Officer officer, CancellationToken ct = default)
    {
        var visible = await VisibleTicketsAsync(_db.Tickets.AsNoTracking(), officer, ct);
        return await visible.AnyAsync(t => t.Id == ticketId, ct);
    }

    private async Task<List<Node>> LoadTreeAsync(CancellationToken ct) =>
        _tree ??= await _db.Jurisdictions
            .AsNoTracking()
            .Select(j => new Node(j.Id, j.ParentId))
            .ToListAsync(ct);
}
