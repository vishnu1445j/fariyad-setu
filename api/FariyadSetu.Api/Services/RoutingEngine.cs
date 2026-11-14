using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Services;

/// <summary>What the routing rules decided for one complaint.</summary>
public record RoutingDecision(
    RoutingLevel Level,
    Guid BranchId,
    Guid JurisdictionId,
    Guid? OfficerId,
    int SlaDays,
    Priority Priority,
    TicketStatus Status,
    string Explanation);

public interface IRoutingEngine
{
    Task<RoutingDecision> RouteAsync(Guid subCategoryId, Guid villageId, CancellationToken ct = default);

    /// <summary>
    /// Re-route an already assigned ticket. The first re-route is the officer's own call;
    /// a second one goes to the TDO instead, so a complaint cannot be passed around forever.
    /// </summary>
    Task<RoutingDecision> RerouteAsync(Ticket ticket, Guid newBranchId, CancellationToken ct = default);
}

/// <summary>
/// CLAUDE.md section 4, in order:
///   1. routing_rule(sub_category) gives the level, the branch, the SLA days and the priority
///   2. the officer is whoever holds that branch for the complaint village's jurisdiction
///   3. External subjects become Forwarded, but keep their own SLA
///   4. one re-route, then the TDO
///
/// Nothing here hard-codes a subject or a branch: change the behaviour by editing
/// data/sla.csv and re-seeding, not by editing this file.
/// </summary>
public class RoutingEngine : IRoutingEngine
{
    private readonly AppDbContext _db;
    private readonly ILogger<RoutingEngine> _log;

    public RoutingEngine(AppDbContext db, ILogger<RoutingEngine> log)
    {
        _db = db;
        _log = log;
    }

    public async Task<RoutingDecision> RouteAsync(Guid subCategoryId, Guid villageId, CancellationToken ct = default)
    {
        var rule = await _db.RoutingRules
            .Include(r => r.Branch)
            .Include(r => r.SubCategory)
            .FirstOrDefaultAsync(r => r.SubCategoryId == subCategoryId, ct)
            ?? throw new RoutingException(
                $"No routing rule for sub-category {subCategoryId}. Every sub-category needs one row in data/sla.csv.");

        var village = await _db.Jurisdictions.FirstOrDefaultAsync(j => j.Id == villageId, ct)
            ?? throw new RoutingException($"Village {villageId} not found.");

        // External work is not ours to do, but it is ours to chase: Forwarded, with its own clock.
        if (rule.Level == RoutingLevel.External)
        {
            var contact = await _db.Officers.FirstOrDefaultAsync(
                o => o.BranchId == rule.BranchId && o.Role == OfficerRole.ExternalContact && o.IsActive, ct);

            var district = await FindAncestorAsync(village, JurisdictionLevel.District, ct) ?? village;

            return new RoutingDecision(
                RoutingLevel.External, rule.BranchId, district.Id, contact?.Id,
                rule.SlaDays, rule.Priority, TicketStatus.Forwarded,
                $"{rule.SubCategory.NameEn} is handled by {rule.Branch.NameEn}, outside the Panchayat system.");
        }

        var targetLevel = ToJurisdictionLevel(rule.Level);
        var jurisdiction = await FindAncestorAsync(village, targetLevel, ct)
            ?? throw new RoutingException(
                $"Village {village.Code} has no {targetLevel} ancestor - the jurisdiction tree is incomplete.");

        var officer = await FindOfficerAsync(jurisdiction, rule.BranchId, rule.Level, ct);

        if (officer is null)
        {
            _log.LogWarning(
                "No officer holds branch {Branch} at {Level} {Jurisdiction}; ticket will wait in the queue unassigned",
                rule.Branch.Code, rule.Level, jurisdiction.Code);
        }

        return new RoutingDecision(
            rule.Level, rule.BranchId, jurisdiction.Id, officer?.Id,
            rule.SlaDays, rule.Priority, TicketStatus.Assigned,
            $"{rule.SubCategory.NameEn} -> {rule.Branch.NameEn} at {jurisdiction.NameEn} ({rule.Level}), {rule.SlaDays} working days.");
    }

    public async Task<RoutingDecision> RerouteAsync(Ticket ticket, Guid newBranchId, CancellationToken ct = default)
    {
        if (ticket.AssignedJurisdictionId is null || ticket.RoutingLevel is null)
        {
            throw new RoutingException("A ticket must be routed before it can be re-routed.");
        }

        var jurisdiction = await _db.Jurisdictions
            .FirstAsync(j => j.Id == ticket.AssignedJurisdictionId.Value, ct);

        var slaDays = ticket.SlaDays ?? 0;

        // Second re-route: the TDO decides, not the branch.
        if (ticket.RerouteCount >= 1)
        {
            var taluka = await FindSelfOrAncestorAsync(jurisdiction, JurisdictionLevel.Taluka, ct);
            var tdo = taluka is null
                ? null
                : await _db.Officers.FirstOrDefaultAsync(
                    o => o.JurisdictionId == taluka.Id && o.Role == OfficerRole.Tdo && o.IsActive, ct);

            if (tdo is not null)
            {
                return new RoutingDecision(
                    RoutingLevel.Taluka, ticket.AssignedBranchId ?? newBranchId, taluka!.Id, tdo.Id,
                    slaDays, ticket.Priority, TicketStatus.Assigned,
                    "Second re-route: sent to the Taluka Development Officer to decide.");
            }

            _log.LogWarning("Second re-route for {TicketNo} but no TDO found for {Jurisdiction}",
                ticket.TicketNo, jurisdiction.Code);
        }

        var branch = await _db.Branches.FirstOrDefaultAsync(b => b.Id == newBranchId, ct)
            ?? throw new RoutingException($"Branch {newBranchId} not found.");

        var level = ticket.RoutingLevel.Value;

        // The new branch may not work at the current level - walk up until one does.
        while (!branch.WorksAt(level) && level != RoutingLevel.District)
        {
            level = level == RoutingLevel.GramPanchayat ? RoutingLevel.Taluka : RoutingLevel.District;
        }

        var targetJurisdiction = await FindSelfOrAncestorAsync(jurisdiction, ToJurisdictionLevel(level), ct)
            ?? jurisdiction;

        var officer = await FindOfficerAsync(targetJurisdiction, newBranchId, level, ct);

        return new RoutingDecision(
            level, newBranchId, targetJurisdiction.Id, officer?.Id,
            slaDays, ticket.Priority, TicketStatus.Assigned,
            $"Re-routed to {branch.NameEn} at {targetJurisdiction.NameEn} ({level}).");
    }

    /// <summary>
    /// Who holds this branch here? At Gram Panchayat level the Talati is the single point of
    /// contact for every subject, which is open question 2.3 in docs/open-questions.md.
    /// </summary>
    private async Task<Officer?> FindOfficerAsync(
        Jurisdiction jurisdiction, Guid branchId, RoutingLevel level, CancellationToken ct)
    {
        // A real officer (signed up, IsSample = false) takes the desk over from the sample one.
        var exact = await _db.Officers.OrderBy(o => o.IsSample).FirstOrDefaultAsync(
            o => o.JurisdictionId == jurisdiction.Id && o.BranchId == branchId && o.IsActive, ct);
        if (exact is not null) return exact;

        if (level == RoutingLevel.GramPanchayat)
        {
            var talati = await _db.Officers.OrderBy(o => o.IsSample).FirstOrDefaultAsync(
                o => o.JurisdictionId == jurisdiction.Id && o.Role == OfficerRole.Talati && o.IsActive, ct);
            if (talati is not null) return talati;
        }

        // Nobody here - fall back to whoever runs this jurisdiction, so no ticket is orphaned.
        var head = level switch
        {
            RoutingLevel.Taluka => OfficerRole.Tdo,
            RoutingLevel.District => OfficerRole.Ddo,
            _ => (OfficerRole?)null
        };

        if (head is not null)
        {
            return await _db.Officers.OrderBy(o => o.IsSample).FirstOrDefaultAsync(
                o => o.JurisdictionId == jurisdiction.Id && o.Role == head.Value && o.IsActive, ct);
        }

        return null;
    }

    private static JurisdictionLevel ToJurisdictionLevel(RoutingLevel level) => level switch
    {
        RoutingLevel.GramPanchayat => JurisdictionLevel.GramPanchayat,
        RoutingLevel.Taluka => JurisdictionLevel.Taluka,
        RoutingLevel.District => JurisdictionLevel.District,
        _ => throw new RoutingException($"{level} is not a level in the jurisdiction tree.")
    };

    private async Task<Jurisdiction?> FindSelfOrAncestorAsync(
        Jurisdiction from, JurisdictionLevel level, CancellationToken ct) =>
        from.Level == level ? from : await FindAncestorAsync(from, level, ct);

    /// <summary>Walks up the tree. It is at most District → Taluka → GP → Village, so this is 3 hops.</summary>
    private async Task<Jurisdiction?> FindAncestorAsync(
        Jurisdiction from, JurisdictionLevel level, CancellationToken ct)
    {
        var current = from;
        var guard = 0;

        while (current is not null && guard++ < 10)
        {
            if (current.Level == level) return current;
            if (current.ParentId is null) return null;
            current = await _db.Jurisdictions.FirstOrDefaultAsync(j => j.Id == current.ParentId, ct);
        }

        if (guard >= 10)
        {
            throw new RoutingException($"The jurisdiction tree above {from.Code} loops back on itself.");
        }
        return null;
    }
}

public class RoutingException : Exception
{
    public RoutingException(string message) : base(message) { }
}
