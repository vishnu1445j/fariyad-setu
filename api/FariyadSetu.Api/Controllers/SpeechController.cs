using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Dtos;
using FariyadSetu.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FariyadSetu.Api.Controllers;

/// <summary>
/// Speech, scans and app settings. The AI service is internal-only, so the browser reaches
/// speech recognition and OCR through here - and never learns where port 8000 is.
/// </summary>
[ApiController]
[Produces("application/json")]
public class SpeechController : ControllerBase
{
    private readonly IAiClient _ai;
    private readonly ITicketService _tickets;
    private readonly IAttachmentService _attachments;
    private readonly ITicketDetailLoader _details;
    private readonly IConfiguration _config;

    public SpeechController(
        IAiClient ai, ITicketService tickets, IAttachmentService attachments,
        ITicketDetailLoader details, IConfiguration config)
    {
        _ai = ai;
        _tickets = tickets;
        _attachments = attachments;
        _details = details;
        _config = config;
    }

    /// <summary>What the web app needs before sign-in: whether to show the demo panel.</summary>
    [HttpGet("api/config")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AppConfigDto), StatusCodes.Status200OK)]
    public ActionResult<AppConfigDto> Config()
    {
        var demo = _config["DEMO_MODE"]?.Equals("true", StringComparison.OrdinalIgnoreCase) ?? false;
        var password = _config["DEMO_OFFICER_PASSWORD"];
        return Ok(new AppConfigDto(demo, typeof(Program).Assembly.GetName().Version?.ToString() ?? "1.0")
        {
            OneClickDemoLogin = demo && (string.IsNullOrWhiteSpace(password) || password == "demo1234")
        });
    }

    /// <summary>
    /// Speech to Gujarati text, without filing anything. The citizen app calls this first and
    /// shows the transcript with ✅ / ✏️ buttons (CLAUDE.md section 7) before a ticket exists.
    /// </summary>
    /// <param name="audio">webm/opus from the browser, or wav / ogg.</param>
    /// <param name="hint">DEMO_MODE only: which sample transcript to use, e.g. demo-fallen-wire.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPost("api/speech/transcribe")]
    [Authorize(Policy = JwtTokenService.AnyUserPolicy)]
    [RequestSizeLimit(AttachmentService.MaxAudioBytes)]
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
    /// Read a scanned paper complaint (operator console). Only the sample scans in
    /// data/samples/scans can be read until an OCR engine is chosen - the answer says so.
    /// </summary>
    [HttpPost("api/ocr")]
    [Authorize]
    [RequestSizeLimit(AttachmentService.MaxImageBytes)]
    [ProducesResponseType(typeof(AiTranscript), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status501NotImplemented)]
    public async Task<ActionResult<AiTranscript>> Ocr(IFormFile image, [FromForm] string? hint, CancellationToken ct)
    {
        if (image is null || image.Length == 0) return BadRequest(new { error = "No image was sent." });

        try
        {
            await using var stream = image.OpenReadStream();
            return Ok(await _ai.OcrAsync(stream, image.FileName, image.ContentType, hint, ct));
        }
        catch (AiUnavailableException ex)
        {
            return StatusCode(StatusCodes.Status501NotImplemented, new { error = ex.Message });
        }
    }

    /// <summary>
    /// File a complaint by voice in one step: transcribe, then create the ticket exactly as if
    /// the transcript had been typed, and keep the recording as an attachment so the officer
    /// can listen to it.
    /// </summary>
    [HttpPost("api/tickets/voice")]
    [Authorize]
    [RequestSizeLimit(AttachmentService.MaxAudioBytes)]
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

        buffer.Position = 0;
        await _attachments.AddAsync(ticket.Id, null, AttachmentKind.Audio, audio.FileName, audio.ContentType, buffer, ct);

        return Created($"/api/tickets/{ticket.TicketNo}/status", new VoiceTicketDto(
            await _details.LoadAsync(ticket.Id, ct),
            transcript.TextGu, transcript.Engine, transcript.Confidence, transcript.IsDemo));
    }
}
