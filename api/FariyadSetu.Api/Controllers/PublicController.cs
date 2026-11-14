using FariyadSetu.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FariyadSetu.Api.Controllers;

/// <summary>The landing page's public numbers. Read-only, aggregates only, no sign-in.</summary>
[ApiController]
[Route("api/public")]
[AllowAnonymous]
[Produces("application/json")]
public class PublicController : ControllerBase
{
    private readonly IPublicStatsService _stats;

    public PublicController(IPublicStatsService stats) => _stats = stats;

    [HttpGet("stats")]
    [ResponseCache(Duration = 300, Location = ResponseCacheLocation.Any)]
    [ProducesResponseType(typeof(PublicStatsDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<PublicStatsDto>> Stats(CancellationToken ct) => Ok(await _stats.GetAsync(ct));
}
