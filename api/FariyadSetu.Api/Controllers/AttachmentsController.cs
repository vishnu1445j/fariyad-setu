using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Dtos;
using FariyadSetu.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Controllers;

/// <summary>
/// Photos, scans and voice notes on a ticket. Upload and download both check that the officer
/// may see the ticket - a citizen's voice is personal data, the same as their mobile number.
/// </summary>
[ApiController]
[Authorize]
[Produces("application/json")]
public class AttachmentsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IAttachmentService _attachments;
    private readonly IJurisdictionScope _scope;

    public AttachmentsController(AppDbContext db, IAttachmentService attachments, IJurisdictionScope scope)
    {
        _db = db;
        _attachments = attachments;
        _scope = scope;
    }

    /// <summary>
    /// Attach a file. kind = ProofPhoto (the officer's proof of work, before resolving),
    /// Photo, Scan (a paper letter) or Audio. Images up to 8 MB, audio up to 10 MB.
    /// </summary>
    [HttpPost("api/tickets/{ticketId:guid}/attachments")]
    [RequestSizeLimit(AttachmentService.MaxAudioBytes + 64 * 1024)]
    [ProducesResponseType(typeof(AttachmentDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AttachmentDto>> Upload(
        Guid ticketId, IFormFile file, [FromForm] AttachmentKind kind = AttachmentKind.ProofPhoto,
        CancellationToken ct = default)
    {
        var officer = await CurrentOfficerAsync(ct);
        if (officer is null) return Unauthorized();
        if (!await _scope.CanSeeAsync(ticketId, officer, ct)) return NotFound();
        if (file is null || file.Length == 0) return BadRequest(new { error = "No file was sent." });

        await using var stream = file.OpenReadStream();
        var a = await _attachments.AddAsync(ticketId, officer.Id, kind, file.FileName, file.ContentType, stream, ct);

        return Created($"/api/attachments/{a.Id}",
            new AttachmentDto(a.Id, a.Kind.ToString(), a.FileName, a.ContentType, a.SizeBytes, a.CreatedAt));
    }

    /// <summary>The file itself, for the audio player and the photo viewer.</summary>
    [HttpGet("api/attachments/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Download(Guid id, CancellationToken ct)
    {
        var officer = await CurrentOfficerAsync(ct);
        if (officer is null) return Unauthorized();

        var found = await _attachments.FindAsync(id, ct);
        if (found is null) return NotFound();

        var (attachment, path) = found.Value;
        if (!await _scope.CanSeeAsync(attachment.TicketId, officer, ct)) return NotFound();

        // Range processing lets the browser's audio player seek.
        return PhysicalFile(path, attachment.ContentType, attachment.FileName, enableRangeProcessing: true);
    }

    private async Task<Officer?> CurrentOfficerAsync(CancellationToken ct)
    {
        var id = User.OfficerId();
        return id is null ? null : await _db.Officers.FirstOrDefaultAsync(o => o.Id == id.Value, ct);
    }
}
