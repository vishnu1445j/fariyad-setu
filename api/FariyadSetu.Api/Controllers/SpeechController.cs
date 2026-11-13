using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Dtos;
using FariyadSetu.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Controllers;

/// <summary>
/// Voice complaints. The AI service is internal-only, so the citizen app reaches speech
/// recognition through here - which also means the browser never learns where port 8000 is.
/// </summary>
[ApiController]
[Produces("application/json")]
public class SpeechController : ControllerBase
{
    /// <summary>Two minutes of opus is well under 1 MB; anything near this is not a voice note.</summary>
    private const long MaxAudioBytes = 10 * 1024 * 1024;

    private readonly IAiClient _ai;
    private readonly ITicketService _tickets;
    private readonly AppDbContext _db;
    private readonly IFieldProtector _protector;
    private readonly TimeProvider _time;
    private readonly IConfiguration _config;

    public SpeechController(
        IAiClient ai, ITicketService tickets, AppDbContext db, IFieldProtector protector,
        TimeProvider time, IConfiguration config)
    {
        _ai = ai;
        _tickets = tickets;
        _db = db;
        _protector = protector;
        _time = time;
        _config = config;
    }

    /// <summary>
    /// Speech to Gujarati text, without filing anything. The citizen app calls this first and
    /// shows the transcript with ✅ / ✏️ buttons (CLAUDE.md section 7) before a ticket exists.
    /// </summary>
    /// <param name="audio">webm/opus from the browser, or wav / ogg.</param>
    /// <param name="hint">DEMO_MODE only: which sample transcript to use, e.g. demo-fallen-wire.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPost("api/speech/transcribe")]
    [AllowAnonymous]
    [RequestSizeLimit(MaxAudioBytes)]
    [ProducesResponseType(typeof(AiTranscript), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<AiTranscript>> Transcribe(IFormFile audio, [FromForm] string? hint, CancellationToken ct)
    {
        if (audio is null || audio.Length == 0) return BadRequest(new { error = "No audio was sent." });

        try
        {
            await using var stream = audio.OpenReadStream();
            return Ok(await _ai.TranscribeAsync(stream, audio.FileName, audio.ContentType, hint, ct));
        }
        catch (AiUnavailableException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = ex.Message });
        }
    }

    /// <summary>
    /// File a complaint by voice in one step: transcribe, then create the ticket exactly as if
    /// the transcript had been typed, and keep the recording as an attachment so the officer
    /// can listen to it.
    /// </summary>
    [HttpPost("api/tickets/voice")]
    [AllowAnonymous]
    [RequestSizeLimit(MaxAudioBytes)]
    [ProducesResponseType(typeof(VoiceTicketDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<VoiceTicketDto>> FileByVoice(
        IFormFile audio,
        [FromForm] string mobile,
        [FromForm] string? villageCode,
        [FromForm] string? subCategoryCode,
        [FromForm] TicketChannel channel = TicketChannel.CitizenApp,
        [FromForm] string? hint = null,
        CancellationToken ct = default)
    {
        if (audio is null || audio.Length == 0) return BadRequest(new { error = "No audio was sent." });
        if (string.IsNullOrWhiteSpace(mobile)) return BadRequest(new { error = "A mobile number is required." });

        // Read once into memory: it goes to the AI service and then to disk.
        await using var buffer = new MemoryStream();
        await audio.CopyToAsync(buffer, ct);

        AiTranscript transcript;
        try
        {
            buffer.Position = 0;
            transcript = await _ai.TranscribeAsync(buffer, audio.FileName, audio.ContentType, hint, ct);
        }
        catch (AiUnavailableException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = ex.Message, advice = "Type the complaint instead, or try again in a minute." });
        }

        var ticket = await _tickets.CreateAsync(new CreateTicketRequest(
            transcript.TextGu, mobile, null, villageCode, null, subCategoryCode, channel, null), ct);

        _db.Attachments.Add(new Attachment
        {
            TicketId = ticket.Id,
            Kind = AttachmentKind.Audio,
            FileName = Path.GetFileName(audio.FileName),
            ContentType = audio.ContentType,
            StoragePath = await SaveRecordingAsync(ticket.Id, audio.FileName, buffer, ct),
            SizeBytes = buffer.Length,
            CreatedAt = _time.GetUtcNow()
        });
        await _db.SaveChangesAsync(ct);

        var detail = await LoadDetailAsync(ticket.Id, ct);
        return Created($"/api/tickets/{ticket.TicketNo}/status", new VoiceTicketDto(
            detail, transcript.TextGu, transcript.Engine, transcript.Confidence, transcript.IsDemo));
    }

    /// <summary>uploads/audio/{ticket id}{ext} under the repo root - git-ignored, never committed.</summary>
    private async Task<string> SaveRecordingAsync(Guid ticketId, string fileName, MemoryStream audio, CancellationToken ct)
    {
        var root = _config["RepoRoot"] ?? AppContext.BaseDirectory;
        var dir = Path.Combine(root, "uploads", "audio");
        Directory.CreateDirectory(dir);

        var ext = Path.GetExtension(fileName);
        if (string.IsNullOrWhiteSpace(ext) || ext.Length > 6) ext = ".webm";

        var relative = Path.Combine("uploads", "audio", ticketId + ext.ToLowerInvariant());
        audio.Position = 0;
        await using var file = System.IO.File.Create(Path.Combine(root, relative));
        await audio.CopyToAsync(file, ct);
        return relative.Replace('\\', '/');
    }

    private async Task<TicketDetailDto> LoadDetailAsync(Guid id, CancellationToken ct)
    {
        var t = await _db.Tickets.AsNoTracking()
            .Include(x => x.Citizen)
            .Include(x => x.SubCategory).ThenInclude(s => s!.Category)
            .Include(x => x.Village)
            .Include(x => x.AssignedBranch)
            .Include(x => x.AssignedOfficer)
            .FirstAsync(x => x.Id == id, ct);
        var events = await _db.TicketEvents.AsNoTracking().Include(e => e.ActorOfficer)
            .Where(e => e.TicketId == id).OrderBy(e => e.CreatedAt).ToListAsync(ct);
        var prediction = await _db.AiPredictions.AsNoTracking()
            .Where(p => p.TicketId == id).OrderByDescending(p => p.CreatedAt).FirstOrDefaultAsync(ct);
        return TicketMapper.ToDetail(t, events, prediction, null, _time.GetUtcNow(), _protector);
    }
}
