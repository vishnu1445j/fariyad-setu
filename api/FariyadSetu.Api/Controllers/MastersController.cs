using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Controllers;

/// <summary>
/// Read-only master data for the UI drop-downs - and for anyone trying the API in Swagger,
/// who needs a real village code and sub-category code to file a complaint with.
/// </summary>
[ApiController]
[Route("api/masters")]
[AllowAnonymous]
[Produces("application/json")]
public class MastersController : ControllerBase
{
    private readonly AppDbContext _db;

    public MastersController(AppDbContext db) => _db = db;

    /// <summary>Every sub-category with the branch and SLA its routing rule points at.</summary>
    [HttpGet("sub-categories")]
    [ProducesResponseType(typeof(IReadOnlyList<SubCategoryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<SubCategoryDto>>> SubCategories(CancellationToken ct)
    {
        var rows = await _db.SubCategories
            .AsNoTracking()
            .Include(s => s.Category)
            .Include(s => s.RoutingRule).ThenInclude(r => r!.Branch)
            .OrderBy(s => s.Category.SortOrder).ThenBy(s => s.SortOrder)
            .ToListAsync(ct);

        return Ok(rows.Select(s => new SubCategoryDto(
            s.Code, s.NameGu, s.NameEn,
            s.Category.Code, s.Category.NameGu,
            s.DefaultPriority.ToString(),
            s.RoutingRule?.Level.ToString(),
            s.RoutingRule?.Branch?.Code,
            s.RoutingRule?.SlaDays)).ToList());
    }

    /// <summary>
    /// Villages, with the Gram Panchayat and taluka above them.
    /// Everything is sample data until the LGD directory arrives - see docs/open-questions.md.
    /// </summary>
    [HttpGet("villages")]
    [ProducesResponseType(typeof(IReadOnlyList<VillageDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<VillageDto>>> Villages(
        [FromQuery] string? search, CancellationToken ct = default)
    {
        var all = await _db.Jurisdictions.AsNoTracking().ToListAsync(ct);
        var byId = all.ToDictionary(j => j.Id);

        var villages = all.Where(j => j.Level == JurisdictionLevel.Village);

        if (!string.IsNullOrWhiteSpace(search))
        {
            villages = villages.Where(v =>
                v.NameGu.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                v.NameEn.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                v.Code.Contains(search, StringComparison.OrdinalIgnoreCase));
        }

        Jurisdiction? Ancestor(Jurisdiction from, JurisdictionLevel level)
        {
            var current = from;
            var guard = 0;
            while (current.ParentId is not null && guard++ < 10)
            {
                if (!byId.TryGetValue(current.ParentId.Value, out var parent)) return null;
                if (parent.Level == level) return parent;
                current = parent;
            }
            return null;
        }

        return Ok(villages
            .OrderBy(v => v.Code)
            .Select(v =>
            {
                var taluka = Ancestor(v, JurisdictionLevel.Taluka);
                return new VillageDto(
                    v.Id, v.Code, v.NameGu, v.NameEn,
                    Ancestor(v, JurisdictionLevel.GramPanchayat)?.NameGu,
                    taluka?.NameGu,
                    v.IsSample)
                {
                    TalukaCode = taluka?.Code,
                    TalukaNameEn = taluka?.NameEn
                };
            })
            .ToList());
    }

    /// <summary>Branches, for the re-route drop-down.</summary>
    [HttpGet("branches")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult> Branches(CancellationToken ct)
    {
        var rows = await _db.Branches.AsNoTracking().OrderBy(b => b.NameEn).ToListAsync(ct);
        return Ok(rows.Select(b => new { b.Code, b.NameGu, b.NameEn, b.Levels, b.IsExternal }));
    }
}
