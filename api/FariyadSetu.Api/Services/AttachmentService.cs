using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Services;

/// <summary>
/// Files attached to a ticket: the citizen's voice note, a scanned letter, photos, and the
/// officer's proof-of-work photo (CLAUDE.md section 8, screen 2).
///
/// Stored on disk under uploads/ at the repo root - git-ignored, because these are a real
/// citizen's voice and photos. The database keeps the path, type and size. Only the API
/// serves them, and only to an officer who may see the ticket.
/// </summary>
public interface IAttachmentService
{
    Task<Attachment> AddAsync(Guid ticketId, Guid? officerId, AttachmentKind kind, string fileName,
        string contentType, Stream content, CancellationToken ct = default);

    /// <summary>The attachment and the absolute path of its file, or null if either is missing.</summary>
    Task<(Attachment Attachment, string FullPath)?> FindAsync(Guid attachmentId, CancellationToken ct = default);
}

public class AttachmentService : IAttachmentService
{
    public const long MaxImageBytes = 8 * 1024 * 1024;
    public const long MaxAudioBytes = 10 * 1024 * 1024;

    private static readonly Dictionary<string, string> ImageTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = ".jpg", ["image/png"] = ".png", ["image/webp"] = ".webp"
    };

    private static readonly Dictionary<string, string> AudioTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["audio/webm"] = ".webm", ["audio/ogg"] = ".ogg", ["audio/wav"] = ".wav", ["audio/x-wav"] = ".wav",
        ["audio/mpeg"] = ".mp3", ["audio/mp4"] = ".m4a", ["video/webm"] = ".webm"   // Chrome labels voice-only webm as video sometimes
    };

    private readonly AppDbContext _db;
    private readonly ITicketEventBus _bus;
    private readonly TimeProvider _time;
    private readonly string _root;

    public AttachmentService(AppDbContext db, ITicketEventBus bus, TimeProvider time, IConfiguration config)
    {
        _db = db;
        _bus = bus;
        _time = time;
        _root = config["RepoRoot"] ?? AppContext.BaseDirectory;
    }

    public async Task<Attachment> AddAsync(Guid ticketId, Guid? officerId, AttachmentKind kind, string fileName,
        string contentType, Stream content, CancellationToken ct = default)
    {
        var ticket = await _db.Tickets.FirstOrDefaultAsync(t => t.Id == ticketId, ct)
            ?? throw new NotFoundException($"Ticket {ticketId} not found.");

        // The MIME type without parameters: "audio/webm;codecs=opus" -> "audio/webm".
        var type = (contentType ?? "").Split(';')[0].Trim();
        var isAudio = kind == AttachmentKind.Audio;
        var allowed = isAudio ? AudioTypes : ImageTypes;
        if (!allowed.TryGetValue(type, out var ext))
        {
            throw new ValidationFailedException(isAudio
                ? $"'{type}' is not an audio type we accept (webm, ogg, wav, mp3, m4a)."
                : $"'{type}' is not an image type we accept (jpeg, png, webp).");
        }

        var limit = isAudio ? MaxAudioBytes : MaxImageBytes;
        await using var buffer = new MemoryStream();
        await CopyWithLimitAsync(content, buffer, limit, ct);
        if (buffer.Length == 0) throw new ValidationFailedException("The file is empty.");

        var attachment = new Attachment
        {
            TicketId = ticket.Id,
            Kind = kind,
            // Only the name, never a client-supplied path. Both separators are stripped on every
            // OS: Path.GetFileName on Linux (the server) does not treat '\' as one, so a phone
            // sending "..\..\evil.jpg" would otherwise keep the path in the name.
            FileName = BareName(string.IsNullOrWhiteSpace(fileName) ? "file" + ext : fileName),
            ContentType = type,
            SizeBytes = buffer.Length,
            UploadedByOfficerId = officerId,
            CreatedAt = _time.GetUtcNow()
        };

        // uploads/<kind>/<ticket id>/<attachment id>.<ext> - the name on disk is ours, not the uploader's.
        var relative = Path.Combine("uploads", kind.ToString().ToLowerInvariant(), ticket.Id.ToString(), attachment.Id + ext);
        var full = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        buffer.Position = 0;
        await using (var file = File.Create(full))
        {
            await buffer.CopyToAsync(file, ct);
        }
        attachment.StoragePath = relative.Replace('\\', '/');

        _db.Attachments.Add(attachment);
        _db.TicketEvents.Add(new TicketEvent
        {
            TicketId = ticket.Id,
            Type = TicketEventType.AttachmentAdded,
            ActorKind = officerId is null ? ActorKind.Citizen : ActorKind.Officer,
            ActorOfficerId = officerId,
            Note = kind switch
            {
                AttachmentKind.ProofPhoto => "કામનો પુરાવો - ફોટો ઉમેર્યો",
                AttachmentKind.Audio => "અવાજની ફરિયાદ સાચવી",
                AttachmentKind.Scan => "સ્કેન કરેલો પત્ર ઉમેર્યો",
                _ => "ફોટો ઉમેર્યો"
            },
            CreatedAt = _time.GetUtcNow()
        });
        await _db.SaveChangesAsync(ct);

        _bus.Publish(new TicketChanged(ticket.Id, ticket.TicketNo, "attachment", null, null,
            ticket.SlaStage, ticket.EscalationLevel, null, Array.Empty<Guid>(), false, kind.ToString(), _time.GetUtcNow()));

        return attachment;
    }

    public async Task<(Attachment Attachment, string FullPath)?> FindAsync(Guid attachmentId, CancellationToken ct = default)
    {
        var attachment = await _db.Attachments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == attachmentId, ct);
        if (attachment is null) return null;

        var full = Path.GetFullPath(Path.Combine(_root, attachment.StoragePath));
        // Belt and braces: never serve anything outside uploads/, whatever the row says.
        var uploads = Path.GetFullPath(Path.Combine(_root, "uploads")) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(uploads, StringComparison.OrdinalIgnoreCase) || !File.Exists(full)) return null;

        return (attachment, full);
    }

    private static async Task CopyWithLimitAsync(Stream source, Stream target, long limit, CancellationToken ct)
    {
        var chunk = new byte[81920];
        long total = 0;
        int read;
        while ((read = await source.ReadAsync(chunk, ct)) > 0)
        {
            total += read;
            if (total > limit)
            {
                throw new ValidationFailedException($"The file is larger than {limit / (1024 * 1024)} MB.");
            }
            await target.WriteAsync(chunk.AsMemory(0, read), ct);
        }
    }

    /// <summary>The last part of a name after any '/' or '\', the same on Windows and Linux.</summary>
    public static string BareName(string name)
    {
        var bare = name[(name.LastIndexOfAny(new[] { '/', '\\' }) + 1)..].Trim();
        return bare.Length == 0 ? "file" : bare;
    }
}
