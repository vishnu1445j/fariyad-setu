using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Dtos;
using FariyadSetu.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Controllers;

/// <summary>
/// The citizen app (CLAUDE.md section 7): mobile OTP sign-in, filing by voice or text, the chat
/// of each complaint, "my complaints", replies and 👍 / 👎.
///
/// Everything after sign-in needs a citizen token, and every lookup is by the citizen's own
/// id - a ticket number belonging to someone else answers 404, never 403, so numbers cannot
/// be probed. The public, no-personal-data view of any ticket is /api/tickets/{no}/status.
/// </summary>
[ApiController]
[Route("api/citizen")]
[Produces("application/json")]
public class CitizenController : ControllerBase
{
    private const double AutoRouteThreshold = 0.75;

    private readonly AppDbContext _db;
    private readonly IOtpService _otp;
    private readonly IJwtTokenService _jwt;
    private readonly IFieldProtector _protector;
    private readonly ITicketService _tickets;
    private readonly IComplaintAnalyzer _analyzer;
    private readonly IAttachmentService _attachments;
    private readonly ICitizenChatWriter _chat;
    private readonly IPushSender _push;
    private readonly TimeProvider _time;

    public CitizenController(
        AppDbContext db, IOtpService otp, IJwtTokenService jwt, IFieldProtector protector,
        ITicketService tickets, IComplaintAnalyzer analyzer, IAttachmentService attachments,
        ICitizenChatWriter chat, IPushSender push, TimeProvider time)
    {
        _push = push;
        _db = db;
        _otp = otp;
        _jwt = jwt;
        _protector = protector;
        _tickets = tickets;
        _analyzer = analyzer;
        _attachments = attachments;
        _chat = chat;
        _time = time;
    }

    // ------------------------------------------------------------------ sign-in

    /// <summary>Send a sign-in code. In DEMO_MODE the code is always 123456 and the answer says so.</summary>
    [HttpPost("otp/request")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(OtpRequestResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(OtpRequestResultDto), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<OtpRequestResultDto>> RequestOtp(OtpRequestDto dto, CancellationToken ct)
    {
        var r = await _otp.RequestAsync(dto.Mobile, ct);
        var body = new OtpRequestResultDto(r.Sent, r.RetryAfterSeconds, r.DemoOtp, r.Error);
        if (r.Sent) return Ok(body);
        return r.RetryAfterSeconds > 0 ? StatusCode(StatusCodes.Status429TooManyRequests, body) : BadRequest(body);
    }

    /// <summary>Check the code; on success the citizen gets a 30-day token. A new number becomes a new citizen.</summary>
    [HttpPost("otp/verify")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(CitizenSessionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<CitizenSessionDto>> VerifyOtp(OtpVerifyDto dto, CancellationToken ct)
    {
        if (!_otp.Verify(dto.Mobile, dto.Otp))
        {
            return Unauthorized(new { error = "The code is wrong or has expired. Ask for a new one." });
        }

        var hash = _protector.Hash(dto.Mobile);
        var citizen = await _db.Citizens.FirstOrDefaultAsync(c => c.MobileHash == hash, ct);
        if (citizen is null)
        {
            var p = _protector.Protect(dto.Mobile);
            citizen = new Citizen { MobileEnc = p.Cipher, MobileHash = p.Hash, MobileLast4 = p.Last4, CreatedAt = _time.GetUtcNow() };
            _db.Citizens.Add(citizen);
            await _db.SaveChangesAsync(ct);
        }

        // They have just proved the number is theirs: real SMS may go to it from now on.
        citizen.MobileVerifiedAt = _time.GetUtcNow();
        await _db.SaveChangesAsync(ct);

        var (token, expires) = _jwt.CreateCitizenToken(citizen);
        await LoadHomeVillageAsync(citizen, ct);
        return Ok(new CitizenSessionDto(token, expires, Me(citizen)));
    }

    [HttpGet("me")]
    [Authorize(Policy = JwtTokenService.CitizenPolicy)]
    [ProducesResponseType(typeof(CitizenMeDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<CitizenMeDto>> GetMe(CancellationToken ct)
    {
        var citizen = await CurrentAsync(ct);
        if (citizen is null) return Unauthorized();
        await LoadHomeVillageAsync(citizen, ct);
        return Ok(Me(citizen));
    }

    // ------------------------------------------------------------------ filing

    /// <summary>
    /// What the AI makes of the text, before anything is filed - so the bot can show
    /// "પાણી → સપ્લાય નથી" and let the citizen say ✅ or ✏️. Nothing is stored.
    /// </summary>
    [HttpPost("analyze")]
    [Authorize(Policy = JwtTokenService.CitizenPolicy)]
    [ProducesResponseType(typeof(AnalyzePreviewResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AnalyzePreviewResultDto>> Analyze(AnalyzePreviewDto dto, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(dto.Text)) return BadRequest(new { error = "Say or write the complaint first." });

        var a = await _analyzer.AnalyzeAsync(new ComplaintAnalysisRequest(dto.Text.Trim(), null, dto.VillageCode), ct);
        var sub = a.SubCategoryCode is null
            ? null
            : await _db.SubCategories.AsNoTracking().Include(s => s.Category).FirstOrDefaultAsync(s => s.Code == a.SubCategoryCode, ct);

        return Ok(new AnalyzePreviewResultDto(
            sub?.Category.Code, sub?.Category.NameGu, sub?.Category.NameEn,
            sub?.Code, sub?.NameGu, sub?.NameEn,
            (a.Priority ?? sub?.DefaultPriority)?.ToString(),
            a.Confidence,
            sub is not null && a.Confidence >= AutoRouteThreshold,
            a.Engine,
            a.SafetyOverrideCode,
            a.VillageCode));
    }

    /// <summary>
    /// File a complaint from the app. Multipart: text (the confirmed transcript or typed
    /// words), villageCode, optional audio (the recording), photo, lat/lng/accuracy, and
    /// clientRef - the app's own id, so a resend from the offline queue is not filed twice.
    /// </summary>
    [HttpPost("tickets")]
    [Authorize(Policy = JwtTokenService.CitizenPolicy)]
    [RequestSizeLimit(AttachmentService.MaxAudioBytes + AttachmentService.MaxImageBytes)]
    [ProducesResponseType(typeof(CitizenFileResultDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(CitizenFileResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<CitizenFileResultDto>> File(
        [FromForm] string text,
        [FromForm] string? villageCode,
        [FromForm] string? clientRef,
        [FromForm] double? lat,
        [FromForm] double? lng,
        [FromForm] double? accuracy,
        [FromForm] bool? needsReview,
        IFormFile? audio,
        IFormFile? photo,
        CancellationToken ct)
    {
        var citizen = await CurrentAsync(ct);
        if (citizen is null) return Unauthorized();
        if (string.IsNullOrWhiteSpace(text)) return BadRequest(new { error = "The complaint is empty." });
        if (text.Length > 4000) return BadRequest(new { error = "The complaint is too long." });
        if (clientRef is { Length: > 64 }) return BadRequest(new { error = "clientRef is too long." });
        if (audio is { Length: > AttachmentService.MaxAudioBytes }) return BadRequest(new { error = "The recording is too large." });
        if (photo is { Length: > AttachmentService.MaxImageBytes }) return BadRequest(new { error = "The photo is too large." });

        // Sent before? (The offline queue retries until it gets an answer.)
        if (!string.IsNullOrWhiteSpace(clientRef))
        {
            var existing = await _db.Tickets.AsNoTracking()
                .FirstOrDefaultAsync(t => t.CitizenId == citizen.Id && t.ClientRef == clientRef, ct);
            if (existing is not null)
            {
                return Ok(new CitizenFileResultDto(await TicketDtoAsync(existing.Id, ct), await MessagesAsync(existing.Id, ct), true));
            }
        }

        GeoPoint? location = lat is >= -90 and <= 90 && lng is >= -180 and <= 180
            ? new GeoPoint(lat.Value, lng.Value, accuracy is > 0 ? accuracy : null)
            : null;

        var startedAt = _time.GetUtcNow();
        var mobile = _protector.Unprotect(citizen.MobileEnc);

        var ticket = await _tickets.CreateAsync(new CreateTicketRequest(
            text.Trim(), mobile, null, villageCode, null, null, TicketChannel.CitizenApp, null, location, clientRef,
            CitizenAskedReview: needsReview == true), ct);

        Attachment? audioAtt = null;
        if (audio is { Length: > 0 })
        {
            await using var s = audio.OpenReadStream();
            audioAtt = await _attachments.AddAsync(ticket.Id, null, AttachmentKind.Audio, audio.FileName, audio.ContentType, s, ct);
        }
        Attachment? photoAtt = null;
        if (photo is { Length: > 0 })
        {
            await using var s = photo.OpenReadStream();
            photoAtt = await _attachments.AddAsync(ticket.Id, null, AttachmentKind.Photo, photo.FileName, photo.ContentType, s, ct);
        }

        // The citizen's own bubbles, timed just before the bot's "registered" answer.
        _db.ChatMessages.Add(new ChatMessage
        {
            TicketId = ticket.Id, CitizenId = citizen.Id, Direction = ChatDirection.Inbound,
            Kind = audioAtt is null ? ChatMessageKind.Text : ChatMessageKind.Audio,
            BodyGu = text.Trim(), AttachmentId = audioAtt?.Id, CreatedAt = startedAt
        });
        if (photoAtt is not null)
        {
            _db.ChatMessages.Add(new ChatMessage
            {
                TicketId = ticket.Id, CitizenId = citizen.Id, Direction = ChatDirection.Inbound,
                Kind = ChatMessageKind.Image, AttachmentId = photoAtt.Id, CreatedAt = startedAt.AddMilliseconds(1)
            });
        }
        // "🙋 send to a person": say plainly what happens next, in the chat history itself.
        if (needsReview == true)
        {
            _db.ChatMessages.Add(new ChatMessage
            {
                TicketId = ticket.Id, CitizenId = citizen.Id, Direction = ChatDirection.Outbound,
                BodyGu = "બરાબર. AI નો વિષય બાજુએ મૂકીને એક અધિકારી તમારી ફરિયાદ વાંચશે અને તેને સાચા વિભાગમાં મોકલશે.",
                BodyEn = "All right. An officer will read your complaint, ignoring the AI's subject, and send it to the right branch.",
                CreatedAt = startedAt.AddMilliseconds(2)
            });
        }
        await _db.SaveChangesAsync(ct);

        // The bot's bubbles are written by CitizenChatService a moment later; wait briefly so
        // the answer already carries "registered", without ever hanging the request on it.
        var messages = await WaitForBotAsync(ticket.Id, TimeSpan.FromSeconds(2), ct);

        return StatusCode(StatusCodes.Status201Created,
            new CitizenFileResultDto(await TicketDtoAsync(ticket.Id, ct), messages, false));
    }

    // ------------------------------------------------------------------ my complaints

    [HttpGet("tickets")]
    [Authorize(Policy = JwtTokenService.CitizenPolicy)]
    [ProducesResponseType(typeof(IReadOnlyList<CitizenTicketDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CitizenTicketDto>>> Mine(CancellationToken ct)
    {
        var citizenId = User.CitizenId();
        if (citizenId is null) return Unauthorized();

        var ids = await _db.Tickets.AsNoTracking()
            .Where(t => t.CitizenId == citizenId)
            .OrderByDescending(t => t.CreatedAt)
            .Take(100)
            .Select(t => t.Id)
            .ToListAsync(ct);

        var list = new List<CitizenTicketDto>();
        foreach (var id in ids) list.Add(await TicketDtoAsync(id, ct));
        return Ok(list.OrderByDescending(t => t.LastActivityAt).ToList());
    }

    [HttpGet("tickets/{ticketNo}")]
    [Authorize(Policy = JwtTokenService.CitizenPolicy)]
    [ProducesResponseType(typeof(CitizenTicketDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CitizenTicketDetailDto>> One(string ticketNo, CancellationToken ct)
    {
        var ticket = await MineAsync(ticketNo, ct);
        if (ticket is null) return NotFound(new { error = $"No complaint {ticketNo} in your account." });

        var events = await _db.TicketEvents.AsNoTracking().Where(e => e.TicketId == ticket.Id).ToListAsync(ct);
        var full = await _db.Tickets.AsNoTracking()
            .Include(t => t.SubCategory).ThenInclude(s => s!.Category).Include(t => t.Village)
            .FirstAsync(t => t.Id == ticket.Id, ct);

        var attachments = await _db.Attachments.AsNoTracking()
            .Where(a => a.TicketId == ticket.Id)
            .OrderBy(a => a.CreatedAt)
            .Select(a => new AttachmentDto(a.Id, a.Kind.ToString(), a.FileName, a.ContentType, a.SizeBytes, a.CreatedAt))
            .ToListAsync(ct);

        return Ok(new CitizenTicketDetailDto(
            await TicketDtoAsync(ticket.Id, ct),
            TicketMapper.ToPublicStatus(full, events).Timeline,
            await MessagesAsync(ticket.Id, ct),
            attachments));
    }

    /// <summary>Just the chat bubbles - what the open chat screen polls for.</summary>
    [HttpGet("tickets/{ticketNo}/messages")]
    [Authorize(Policy = JwtTokenService.CitizenPolicy)]
    [ProducesResponseType(typeof(IReadOnlyList<CitizenMessageDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CitizenMessageDto>>> Messages(string ticketNo, CancellationToken ct)
    {
        var ticket = await MineAsync(ticketNo, ct);
        return ticket is null ? NotFound() : Ok(await MessagesAsync(ticket.Id, ct));
    }

    /// <summary>The citizen writes in a complaint's chat - the answer to an officer's question, or anything else.</summary>
    [HttpPost("tickets/{ticketNo}/messages")]
    [Authorize(Policy = JwtTokenService.CitizenPolicy)]
    [ProducesResponseType(typeof(IReadOnlyList<CitizenMessageDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CitizenMessageDto>>> Reply(string ticketNo, CitizenReplyDto dto, CancellationToken ct)
    {
        var ticket = await MineAsync(ticketNo, ct);
        if (ticket is null) return NotFound();
        if (string.IsNullOrWhiteSpace(dto.Text)) return BadRequest(new { error = "The message is empty." });
        if (dto.Text.Length > 2000) return BadRequest(new { error = "The message is too long." });

        _db.ChatMessages.Add(new ChatMessage
        {
            TicketId = ticket.Id, CitizenId = ticket.CitizenId, Direction = ChatDirection.Inbound,
            Kind = ChatMessageKind.Text, BodyGu = dto.Text.Trim(), CreatedAt = _time.GetUtcNow()
        });
        await _db.SaveChangesAsync(ct);
        await _tickets.CitizenReplyAsync(ticket.Id, dto.Text.Trim(), ct);

        return Ok(await WaitForBotAsync(ticket.Id, TimeSpan.FromSeconds(1), ct));
    }

    /// <summary>👍 / 👎 after the work is reported done. 👎 within 7 days reopens it.</summary>
    [HttpPost("tickets/{ticketNo}/feedback")]
    [Authorize(Policy = JwtTokenService.CitizenPolicy)]
    [ProducesResponseType(typeof(CitizenTicketDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<CitizenTicketDetailDto>> Feedback(string ticketNo, CitizenFeedbackDto dto, CancellationToken ct)
    {
        var ticket = await MineAsync(ticketNo, ct);
        if (ticket is null) return NotFound();
        if (ticket.Status is not (TicketStatus.Resolved or TicketStatus.Closed))
        {
            return BadRequest(new { error = "Feedback can only be given once the work has been reported done." });
        }

        if (await _db.Feedbacks.AnyAsync(f => f.TicketId == ticket.Id && f.CreatedAt >= (ticket.ResolvedAt ?? ticket.CreatedAt), ct))
        {
            return Conflict(new { error = "You have already given your opinion on this." });
        }

        _db.ChatMessages.Add(new ChatMessage
        {
            TicketId = ticket.Id, CitizenId = ticket.CitizenId, Direction = ChatDirection.Inbound,
            Kind = ChatMessageKind.Text, BodyGu = dto.IsSatisfied ? "👍" : "👎", CreatedAt = _time.GetUtcNow()
        });
        await _db.SaveChangesAsync(ct);

        await _tickets.AddFeedbackAsync(ticket.Id, dto.IsSatisfied, null, dto.Comment, ct);
        await _chat.AddAsync(ticket.Id, "feedback_thanks", ct);
        await _db.SaveChangesAsync(ct);

        return await One(ticketNo, ct);
    }

    /// <summary>The citizen's own recording, photo, or the officer's proof-of-work photo.</summary>
    [HttpGet("attachments/{id:guid}")]
    [Authorize(Policy = JwtTokenService.CitizenPolicy)]
    public async Task<IActionResult> Attachment(Guid id, CancellationToken ct)
    {
        var citizenId = User.CitizenId();
        var found = await _attachments.FindAsync(id, ct);
        if (found is null || citizenId is null) return NotFound();

        var owner = await _db.Tickets.AsNoTracking()
            .Where(t => t.Id == found.Value.Attachment.TicketId)
            .Select(t => t.CitizenId)
            .FirstOrDefaultAsync(ct);
        if (owner != citizenId) return NotFound();

        return PhysicalFile(found.Value.FullPath, found.Value.Attachment.ContentType, enableRangeProcessing: true);
    }

    // ------------------------------------------------------------------ Web Push (Step 8)

    /// <summary>The VAPID public key the browser subscribes with. Null when push is not configured.</summary>
    [HttpGet("push/key")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(PushKeyDto), StatusCodes.Status200OK)]
    public ActionResult<PushKeyDto> PushKey() => Ok(new PushKeyDto(_push.Enabled ? _push.PublicKey : null));

    /// <summary>
    /// Saves this browser's push subscription for the signed-in citizen. The same endpoint
    /// again (the app re-sends it on every start) just refreshes it - or moves it to whoever is
    /// signed in now, if the phone changed hands.
    /// </summary>
    [HttpPost("push/subscribe")]
    [Authorize(Policy = JwtTokenService.CitizenPolicy)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Subscribe(PushSubscribeDto dto, CancellationToken ct)
    {
        var citizen = await CurrentAsync(ct);
        if (citizen is null) return Unauthorized();
        if (!Uri.TryCreate(dto.Endpoint, UriKind.Absolute, out var endpoint) || endpoint.Scheme != "https")
        {
            return BadRequest(new { error = "Not a push endpoint." });
        }

        var sub = await _db.PushSubscriptions.FirstOrDefaultAsync(s => s.Endpoint == dto.Endpoint, ct);
        if (sub is null)
        {
            sub = new PushSubscription { Endpoint = dto.Endpoint, CreatedAt = _time.GetUtcNow() };
            _db.PushSubscriptions.Add(sub);
        }
        sub.CitizenId = citizen.Id;
        sub.P256dh = dto.Keys.P256dh;
        sub.Auth = dto.Keys.Auth;
        sub.IsActive = true;

        // Push and SMS are written in the language the app is set to.
        if (dto.Lang is "gu" or "en") citizen.PreferredLanguage = dto.Lang;

        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("push/unsubscribe")]
    [Authorize(Policy = JwtTokenService.CitizenPolicy)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Unsubscribe(PushUnsubscribeDto dto, CancellationToken ct)
    {
        var citizenId = User.CitizenId();
        var sub = await _db.PushSubscriptions.FirstOrDefaultAsync(s => s.Endpoint == dto.Endpoint && s.CitizenId == citizenId, ct);
        if (sub is not null)
        {
            sub.IsActive = false;
            await _db.SaveChangesAsync(ct);
        }
        return NoContent();
    }

    // ------------------------------------------------------------------ helpers

    private CitizenMeDto Me(Citizen c)
    {
        var v = c.HomeVillage;
        // The taluka is two levels up: village -> Gram Panchayat -> taluka.
        var taluka = v?.Parent?.Parent;
        return new CitizenMeDto(_protector.MaskFromLast4(c.MobileLast4), c.PreferredLanguage)
        {
            NameGu = c.NameGu,
            HomeVillage = v is null ? null : new CitizenVillageDto(v.Code, v.NameGu, v.NameEn, taluka?.NameGu, taluka?.NameEn),
        };
    }

    private async Task LoadHomeVillageAsync(Citizen c, CancellationToken ct)
    {
        if (c.HomeVillageId is null) return;
        c.HomeVillage = await _db.Jurisdictions.Include(j => j.Parent).ThenInclude(j => j!.Parent)
            .FirstOrDefaultAsync(j => j.Id == c.HomeVillageId, ct);
    }

    /// <summary>
    /// The sign-up details, asked once after the first OTP (team build spec section 5): full
    /// name, village and preferred language. Never an Aadhaar or other ID number.
    /// </summary>
    [HttpPut("me")]
    [Authorize(Policy = JwtTokenService.CitizenPolicy)]
    [ProducesResponseType(typeof(CitizenMeDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<CitizenMeDto>> UpdateMe(CitizenProfileDto dto, CancellationToken ct)
    {
        var citizen = await CurrentAsync(ct);
        if (citizen is null) return Unauthorized();

        var name = (dto.NameGu ?? "").Trim();
        if (name.Length is < 2 or > 80) return BadRequest(new { error = "Write your name (2 to 80 letters)." });
        if (name.Any(char.IsDigit)) return BadRequest(new { error = "A name has no numbers in it." });

        if (!string.IsNullOrWhiteSpace(dto.VillageCode))
        {
            var village = await _db.Jurisdictions.FirstOrDefaultAsync(
                j => j.Code == dto.VillageCode && j.Level == JurisdictionLevel.Village, ct);
            if (village is null) return BadRequest(new { error = "Choose your village from the list." });
            citizen.HomeVillageId = village.Id;
        }
        if (dto.PreferredLanguage is { } lang)
        {
            if (lang is not ("gu" or "en")) return BadRequest(new { error = "Language is gu or en." });
            citizen.PreferredLanguage = lang;
        }
        citizen.NameGu = name;
        await _db.SaveChangesAsync(ct);

        await LoadHomeVillageAsync(citizen, ct);
        return Ok(Me(citizen));
    }

    private async Task<Citizen?> CurrentAsync(CancellationToken ct)
    {
        var id = User.CitizenId();
        return id is null ? null : await _db.Citizens.FirstOrDefaultAsync(c => c.Id == id.Value, ct);
    }

    private async Task<Ticket?> MineAsync(string ticketNo, CancellationToken ct)
    {
        var citizenId = User.CitizenId();
        if (citizenId is null || !TicketNumber.IsValid(ticketNo)) return null;
        return await _db.Tickets.AsNoTracking().FirstOrDefaultAsync(t => t.TicketNo == ticketNo && t.CitizenId == citizenId, ct);
    }

    private async Task<IReadOnlyList<CitizenMessageDto>> MessagesAsync(Guid ticketId, CancellationToken ct) =>
        await _db.ChatMessages.AsNoTracking()
            .Where(m => m.TicketId == ticketId)
            .OrderBy(m => m.CreatedAt)
            .Select(m => new CitizenMessageDto(m.Id, m.Direction.ToString(), m.Kind.ToString(), m.BodyGu, m.BodyEn,
                m.AttachmentId, m.TemplateKey, m.CreatedAt))
            .ToListAsync(ct);

    private async Task<IReadOnlyList<CitizenMessageDto>> WaitForBotAsync(Guid ticketId, TimeSpan max, CancellationToken ct)
    {
        var until = DateTime.UtcNow + max;
        while (true)
        {
            var messages = await MessagesAsync(ticketId, ct);
            var last = messages.Count > 0 ? messages[^1] : null;
            if (last is { Direction: "Outbound" } || DateTime.UtcNow >= until) return messages;
            await Task.Delay(150, ct);
        }
    }

    private async Task<CitizenTicketDto> TicketDtoAsync(Guid id, CancellationToken ct)
    {
        var t = await _db.Tickets.AsNoTracking()
            .Include(x => x.SubCategory).ThenInclude(s => s!.Category)
            .Include(x => x.Village)
            .Include(x => x.AssignedBranch)
            .Include(x => x.DuplicateOf)
            .FirstAsync(x => x.Id == id, ct);

        var now = _time.GetUtcNow();
        var feedback = await _db.Feedbacks.AsNoTracking()
            .Where(f => f.TicketId == id)
            .OrderByDescending(f => f.CreatedAt)
            .Select(f => new { f.IsSatisfied, f.CreatedAt })
            .FirstOrDefaultAsync(ct);
        var lastMessage = await _db.ChatMessages.AsNoTracking()
            .Where(m => m.TicketId == id)
            .MaxAsync(m => (DateTimeOffset?)m.CreatedAt, ct);

        var done = t.Status is TicketStatus.Resolved or TicketStatus.Closed;
        var doneAt = t.ResolvedAt ?? t.ClosedAt;
        var feedbackThisRound = feedback is not null && doneAt is not null && feedback.CreatedAt >= doneAt;
        var canGiveFeedback = done && !feedbackThisRound && doneAt is not null &&
                              (now - doneAt.Value).TotalDays <= TicketService.ReopenWindowDays;

        return new CitizenTicketDto(
            t.TicketNo,
            t.Status.ToString(),
            TicketMapper.StatusGu(t.Status),
            t.SubCategory?.Category?.Code,
            t.SubCategory?.Category?.NameGu,
            t.SubCategory?.Category?.NameEn,
            t.SubCategory?.NameGu,
            t.SubCategory?.NameEn,
            t.Priority.ToString(),
            t.Village?.NameGu,
            t.Village?.NameEn,
            t.AssignedBranch?.NameGu,
            t.CreatedAt,
            t.DueAt,
            TicketMapper.DueState(t, now),
            t.DuplicateOf?.TicketNo,
            canGiveFeedback,
            feedbackThisRound ? feedback!.IsSatisfied : null,
            t.Status == TicketStatus.WaitingForCitizen,
            lastMessage is { } lm && lm > t.CreatedAt ? lm : t.CreatedAt);
    }
}
