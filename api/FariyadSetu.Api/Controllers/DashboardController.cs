using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Dtos;
using FariyadSetu.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Controllers;

/// <summary>
/// The DDO dashboard (CLAUDE.md section 8, screen 4). The DDO and admin see the district; a
/// TDO sees their own taluka whatever they ask for. Every endpoint takes the same filters:
/// from / to (Indian calendar dates, inclusive), taluka, branch and category codes.
/// </summary>
[ApiController]
[Route("api/dashboard")]
[Authorize(Roles = "Ddo,Admin,Tdo")]
[Produces("application/json")]
public class DashboardController : ControllerBase
{
    private const int DefaultDays = 30;
    private const string XlsxType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const int ReportDays = 7;

    private readonly AppDbContext _db;
    private readonly IDashboardService _dashboard;
    private readonly TimeProvider _time;

    public DashboardController(AppDbContext db, IDashboardService dashboard, TimeProvider time)
    {
        _db = db;
        _dashboard = dashboard;
        _time = time;
    }

    /// <summary>Every widget at once, from one snapshot - what the dashboard screen uses.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(DashboardDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<DashboardDto>> All([FromQuery] Filter f, CancellationToken ct) =>
        Ok(await _dashboard.BuildAsync(await ScopeAsync(f, DefaultDays, ct), ct));

    /// <summary>The KPI strip, with "% within SLA" as the headline.</summary>
    [HttpGet("kpis")]
    public async Task<ActionResult<KpiDto>> Kpis([FromQuery] Filter f, CancellationToken ct) =>
        Ok((await _dashboard.BuildAsync(await ScopeAsync(f, DefaultDays, ct), ct)).Kpis);

    [HttpGet("ageing")]
    public async Task<ActionResult<IReadOnlyList<AgeingBucketDto>>> Ageing([FromQuery] Filter f, CancellationToken ct) =>
        Ok((await _dashboard.BuildAsync(await ScopeAsync(f, DefaultDays, ct), ct)).Ageing);

    [HttpGet("matrix")]
    public async Task<ActionResult<MatrixDto>> Matrix([FromQuery] Filter f, CancellationToken ct) =>
        Ok((await _dashboard.BuildAsync(await ScopeAsync(f, DefaultDays, ct), ct)).Matrix);

    [HttpGet("heatmap")]
    public async Task<ActionResult<IReadOnlyList<HeatmapPointDto>>> Heatmap([FromQuery] Filter f, CancellationToken ct) =>
        Ok((await _dashboard.BuildAsync(await ScopeAsync(f, DefaultDays, ct), ct)).Heatmap);

    /// <summary>Pendency, worst first. by = officer (default) or branch.</summary>
    [HttpGet("pendency")]
    public async Task<ActionResult<IReadOnlyList<PendencyRowDto>>> Pendency([FromQuery] Filter f, [FromQuery] string by = "officer", CancellationToken ct = default)
    {
        var d = await _dashboard.BuildAsync(await ScopeAsync(f, DefaultDays, ct), ct);
        return Ok(by == "branch" ? d.PendencyByBranch : d.PendencyByOfficer);
    }

    [HttpGet("hotspots")]
    public async Task<ActionResult<IReadOnlyList<HotspotDto>>> Hotspots([FromQuery] Filter f, CancellationToken ct) =>
        Ok((await _dashboard.BuildAsync(await ScopeAsync(f, DefaultDays, ct), ct)).Hotspots);

    [HttpGet("ai-health")]
    public async Task<ActionResult<AiHealthDto>> AiHealth([FromQuery] Filter f, CancellationToken ct) =>
        Ok((await _dashboard.BuildAsync(await ScopeAsync(f, DefaultDays, ct), ct)).Ai);

    /// <summary>The talukas, branches and categories for the filter drop-downs.</summary>
    [HttpGet("options")]
    public async Task<ActionResult<DashboardOptionsDto>> Options(CancellationToken ct) =>
        Ok(await _dashboard.OptionsAsync(ct));

    /// <summary>Rebuild the view now instead of waiting for the 10-minute job.</summary>
    [HttpPost("refresh")]
    [Authorize(Roles = "Ddo,Admin")]
    public async Task<IActionResult> Refresh(CancellationToken ct)
    {
        await _dashboard.RefreshAsync(ct);
        return NoContent();
    }

    /// <summary>The weekly report as a PDF. Without from/to it covers the last 7 days.</summary>
    [HttpGet("report.pdf")]
    // File results set their own Content-Type. A [Produces] here would make every error
    // (JSON problem details) fail content negotiation and come back as 406 instead.
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> Report([FromQuery] Filter f, CancellationToken ct)
    {
        var d = await _dashboard.BuildAsync(await ScopeAsync(f, ReportDays, ct), ct);
        var pdf = DashboardReports.WeeklyPdf(d, _time.GetUtcNow());
        return File(pdf, "application/pdf", $"fariyad-setu-report-{d.Filter.From:yyyyMMdd}-{d.Filter.To:yyyyMMdd}.pdf");
    }

    /// <summary>
    /// Any list as Excel: pendency-officer, pendency-branch, hotspots, matrix, villages, ageing
    /// or tickets. No citizen data in any of them.
    /// </summary>
    [HttpGet("export.xlsx")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, XlsxType)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Export([FromQuery] Filter f, [FromQuery] string list = "tickets", CancellationToken ct = default)
    {
        if (!DashboardReports.ExportableLists.ContainsKey(list))
        {
            return BadRequest(new { error = $"Unknown list '{list}'. Use one of: {string.Join(", ", DashboardReports.ExportableLists.Keys)}." });
        }

        var q = await ScopeAsync(f, DefaultDays, ct);
        var d = await _dashboard.BuildAsync(q, ct);
        var (facts, _) = await _dashboard.LoadAsync(q, ct);
        var bytes = DashboardReports.Excel(list, d, facts, _time.GetUtcNow());

        return File(bytes, XlsxType,
            $"fariyad-setu-{list}-{q.From:yyyyMMdd}-{q.To:yyyyMMdd}.xlsx");
    }

    public class Filter
    {
        public DateOnly? From { get; set; }
        public DateOnly? To { get; set; }
        public string? Taluka { get; set; }
        public string? Branch { get; set; }
        public string? Category { get; set; }
    }

    private async Task<DashboardQuery> ScopeAsync(Filter f, int defaultDays, CancellationToken ct)
    {
        var officerId = User.OfficerId() ?? throw new UnauthorizedAccessException();
        var officer = await _db.Officers.AsNoTracking().FirstAsync(o => o.Id == officerId, ct);
        return await _dashboard.ScopeAsync(officer, f.From, f.To, f.Taluka, f.Branch, f.Category, defaultDays, ct);
    }
}
