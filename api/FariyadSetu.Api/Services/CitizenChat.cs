using System.Threading.Channels;
using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Services;

/// <summary>
/// Writes the bot's bubbles in the citizen's chat (CLAUDE.md section 7, step 5): one Gujarati
/// message per thing the citizen should hear about, from the chat_gu / chat_en texts in
/// data/templates.json.
///
/// Step 8 adds Web Push and SMS for the same events, built on the same templates.
/// </summary>
public interface ICitizenChatWriter
{
    /// <summary>Adds the bubble for one template to the ticket's chat. Does not save.</summary>
    Task<ChatMessage?> AddAsync(Guid ticketId, string templateKey, CancellationToken ct = default);
}

public class CitizenChatWriter : ICitizenChatWriter
{
    private readonly AppDbContext _db;
    private readonly IMessageTemplates _templates;
    private readonly TimeProvider _time;

    public CitizenChatWriter(AppDbContext db, IMessageTemplates templates, TimeProvider time)
    {
        _db = db;
        _templates = templates;
        _time = time;
    }

    /// <summary>The public status page for a ticket - absolute when PUBLIC_BASE_URL is set.</summary>
    public static string StatusLink(string baseUrl, string ticketNo) => $"{baseUrl}/status/{ticketNo}";

    public async Task<ChatMessage?> AddAsync(Guid ticketId, string templateKey, CancellationToken ct = default)
    {
        if (!_templates.Has(templateKey, "chat_gu")) return null;

        var t = await _db.Tickets
            .Include(x => x.SubCategory).ThenInclude(s => s!.Category)
            .Include(x => x.Village)
            .Include(x => x.AssignedBranch)
            .Include(x => x.AssignedOfficer)
            .Include(x => x.DuplicateOf)
            .FirstOrDefaultAsync(x => x.Id == ticketId, ct);
        if (t is null) return null;

        var now = _time.GetUtcNow();

        // "A complaint on the same subject, no. {ticket_no}, already exists" - the ORIGINAL's number.
        var shownNo = templateKey == "duplicate_linked" && t.DuplicateOf is not null ? t.DuplicateOf.TicketNo : t.TicketNo;

        string? question = null;
        if (templateKey == "info_requested")
        {
            question = await _db.TicketEvents.AsNoTracking()
                .Where(e => e.TicketId == t.Id && e.Type == TicketEventType.InfoRequested)
                .OrderByDescending(e => e.CreatedAt)
                .Select(e => e.Note)
                .FirstOrDefaultAsync(ct);
        }

        var values = new Dictionary<string, string?>
        {
            ["ticket_no"] = shownNo,
            ["category_gu"] = t.SubCategory?.Category?.NameGu,
            ["sub_category_gu"] = t.SubCategory?.NameGu,
            ["village_gu"] = t.Village?.NameGu,
            ["branch_gu"] = t.AssignedBranch?.NameGu,
            ["external_org_gu"] = t.AssignedBranch?.NameGu,
            ["officer_gu"] = t.AssignedOfficer?.NameGu,
            ["due_date"] = t.DueAt is { } due ? IndiaTime.ToIst(due).ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture) : null,
            ["days_overdue"] = t.DueAt is { } d && now > d ? ((int)Math.Ceiling((now - d).TotalDays)).ToString() : null,
            ["remark"] = t.ResolutionRemark,
            ["question"] = question,
            // Relative on purpose: a chat bubble is only ever read inside the app, and the app
            // may be open on localhost, a tunnel URL or the laptop's LAN address. SMS (Step 8)
            // needs an absolute link and uses PUBLIC_BASE_URL.
            ["link"] = StatusLink("", shownNo),
        };

        var message = new ChatMessage
        {
            TicketId = t.Id,
            CitizenId = t.CitizenId,
            Direction = ChatDirection.Outbound,
            Kind = ChatMessageKind.System,
            BodyGu = _templates.Render(templateKey, "chat_gu", values),
            BodyEn = _templates.Render(templateKey, "chat_en", values),
            TemplateKey = templateKey,
            CreatedAt = now
        };
        _db.ChatMessages.Add(message);
        return message;
    }

    /// <summary>
    /// Which chat template, if any, an event on the bus should produce. Status changes carry
    /// their own template; a breach tells the citizen too ("deadline_passed"), because a
    /// citizen who hears nothing when a deadline slips stops trusting the app.
    /// </summary>
    public static string? TemplateForEvent(TicketChanged change) => change switch
    {
        { Kind: "escalation_l1" } => "deadline_passed",
        { NotifyCitizen: true, TemplateKey: { } key } => key,
        _ => null
    };
}

/// <summary>
/// Listens on the event bus and writes the citizen's chat bubbles. Its own queue, so a slow
/// database moment never delays the officers' live updates.
/// </summary>
public class CitizenChatService : BackgroundService
{
    private readonly ChannelReader<TicketChanged> _reader;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<CitizenChatService> _log;

    public CitizenChatService(ITicketEventBus bus, IServiceScopeFactory scopes, ILogger<CitizenChatService> log)
    {
        _reader = bus.Subscribe("citizen-chat");
        _scopes = scopes;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var change in _reader.ReadAllAsync(stoppingToken))
        {
            var key = CitizenChatWriter.TemplateForEvent(change);
            if (key is null) continue;

            try
            {
                using var scope = _scopes.CreateScope();
                var writer = scope.ServiceProvider.GetRequiredService<ICitizenChatWriter>();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                if (await writer.AddAsync(change.TicketId, key, stoppingToken) is not null)
                {
                    await db.SaveChangesAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // A missed bubble is bad; a crashed listener that misses every later one is worse.
                _log.LogError(ex, "Could not write the {Template} chat message for {TicketNo}", key, change.TicketNo);
            }
        }
    }
}
