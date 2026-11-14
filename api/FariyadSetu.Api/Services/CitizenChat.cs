using System.Globalization;
using System.Threading.Channels;
using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Services;

/// <summary>
/// Fills the {placeholders} of data/templates.json for one ticket. Shared by the chat bubble,
/// the push notification and the SMS, so all three always say the same thing.
/// </summary>
public static class TemplateValues
{
    public static string StatusLink(string baseUrl, string ticketNo) => $"{baseUrl}/status/{ticketNo}";

    /// <summary>Loads the ticket with everything a template can mention. Null if it does not exist.</summary>
    public static Task<Ticket?> LoadTicketAsync(AppDbContext db, Guid ticketId, CancellationToken ct) =>
        db.Tickets
            .Include(x => x.SubCategory).ThenInclude(s => s!.Category)
            .Include(x => x.Village)
            .Include(x => x.AssignedBranch)
            .Include(x => x.AssignedOfficer)
            .Include(x => x.DuplicateOf)
            .FirstOrDefaultAsync(x => x.Id == ticketId, ct);

    /// <summary>The placeholder values. linkBase: "" for a relative link (chat, push), PUBLIC_BASE_URL for SMS.</summary>
    public static async Task<Dictionary<string, string?>> BuildAsync(
        AppDbContext db, Ticket t, string templateKey, string linkBase, DateTimeOffset now, CancellationToken ct)
    {
        // "A complaint on the same subject, no. {ticket_no}, already exists" - the ORIGINAL's number.
        var shownNo = templateKey == "duplicate_linked" && t.DuplicateOf is not null ? t.DuplicateOf.TicketNo : t.TicketNo;

        string? question = null;
        if (templateKey == "info_requested")
        {
            question = await db.TicketEvents.AsNoTracking()
                .Where(e => e.TicketId == t.Id && e.Type == TicketEventType.InfoRequested)
                .OrderByDescending(e => e.CreatedAt)
                .Select(e => e.Note)
                .FirstOrDefaultAsync(ct);
        }

        return new Dictionary<string, string?>
        {
            ["ticket_no"] = shownNo,
            // No subject yet (waiting in the triage queue): say so instead of "- -".
            ["category_gu"] = t.SubCategory?.Category?.NameGu ?? "ચકાસણી બાકી",
            ["sub_category_gu"] = t.SubCategory?.NameGu ?? "અધિકારી નક્કી કરશે",
            ["village_gu"] = t.Village?.NameGu,
            ["branch_gu"] = t.AssignedBranch?.NameGu,
            ["external_org_gu"] = t.AssignedBranch?.NameGu,
            ["officer_gu"] = t.AssignedOfficer?.NameGu,
            ["due_date"] = t.DueAt is { } due ? IndiaTime.ToIst(due).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : null,
            ["days_overdue"] = t.DueAt is { } d && now > d ? ((int)Math.Ceiling((now - d).TotalDays)).ToString(CultureInfo.InvariantCulture) : null,
            ["remark"] = t.ResolutionRemark,
            ["question"] = question,
            ["link"] = StatusLink(linkBase, shownNo),
        };
    }
}

/// <summary>
/// Writes the bot's bubbles in the citizen's chat (CLAUDE.md section 7, step 5): one Gujarati
/// message per thing the citizen should hear about, from the chat_gu / chat_en texts in
/// data/templates.json.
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

    /// <summary>The public status page for a ticket.</summary>
    public static string StatusLink(string baseUrl, string ticketNo) => TemplateValues.StatusLink(baseUrl, ticketNo);

    public async Task<ChatMessage?> AddAsync(Guid ticketId, string templateKey, CancellationToken ct = default)
    {
        if (!_templates.Has(templateKey, "chat_gu")) return null;

        var t = await TemplateValues.LoadTicketAsync(_db, ticketId, ct);
        if (t is null) return null;

        var now = _time.GetUtcNow();
        // Relative link on purpose: a chat bubble is only ever read inside the app, and the app
        // may be open on localhost, a tunnel URL or the laptop's LAN address. SMS needs an
        // absolute link and uses PUBLIC_BASE_URL (NotificationService).
        var values = await TemplateValues.BuildAsync(_db, t, templateKey, "", now, ct);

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

        // Every message to a citizen is logged, the chat bubble included (CLAUDE.md section 7).
        _db.Notifications.Add(new Notification
        {
            TicketId = t.Id,
            CitizenId = t.CitizenId,
            Channel = NotificationChannel.Chat,
            TemplateKey = templateKey,
            BodyGu = message.BodyGu,
            BodyEn = message.BodyEn,
            Provider = "chat",
            Status = NotificationStatus.Sent,
            Attempt = 1,
            CreatedAt = now,
            SentAt = now
        });
        return message;
    }

    /// <summary>
    /// Which citizen template, if any, an event on the bus should produce. Status changes carry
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
/// The notification service (CLAUDE.md section 7): listens on the event bus and, for each
/// change, writes the citizen's chat bubble and then plans the push notifications and SMS
/// (NotificationService), which Hangfire delivers and retries. Its own queue, so a slow
/// moment here never delays the officers' live updates.
/// </summary>
public class CitizenChatService : BackgroundService
{
    private readonly ChannelReader<TicketChanged> _reader;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<CitizenChatService> _log;

    public CitizenChatService(ITicketEventBus bus, IServiceScopeFactory scopes, ILogger<CitizenChatService> log)
    {
        _reader = bus.Subscribe("notifications");
        _scopes = scopes;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var change in _reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                var key = CitizenChatWriter.TemplateForEvent(change);
                if (key is not null)
                {
                    var writer = scope.ServiceProvider.GetRequiredService<ICitizenChatWriter>();
                    if (await writer.AddAsync(change.TicketId, key, stoppingToken) is not null)
                    {
                        await db.SaveChangesAsync(stoppingToken);
                    }
                }

                // Push and SMS, for the citizen and for the officers the event names.
                var notifications = scope.ServiceProvider.GetRequiredService<INotificationService>();
                await notifications.PlanAsync(change, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // A missed message is bad; a crashed listener that misses every later one is worse.
                _log.LogError(ex, "Could not notify about {Kind} on {TicketNo}", change.Kind, change.TicketNo);
            }
        }
    }
}
