using System.Threading.Channels;
using FariyadSetu.Api.Domain;

namespace FariyadSetu.Api.Services;

/// <summary>
/// Something happened to a ticket that someone outside the API should hear about.
/// Carries ids and codes only - never a name or a mobile number - so it is safe to log.
/// </summary>
public record TicketChanged(
    Guid TicketId,
    string TicketNo,
    // "status", "sla_reminder", "sla_warning", "escalation_l1", "escalation_l2", "clock".
    string Kind,
    TicketStatus? FromStatus,
    TicketStatus? ToStatus,
    SlaStage SlaStage,
    int EscalationLevel,
    // The entry in data/templates.json that describes this event, when there is one.
    string? TemplateKey,
    // Officers who should be told. Empty when only the citizen is affected.
    IReadOnlyList<Guid> NotifyOfficerIds,
    bool NotifyCitizen,
    string? Note,
    DateTimeOffset At);

/// <summary>
/// The in-process event bus that replaces Redis (CLAUDE.md section 3).
///
/// Publishing never blocks and never fails the request that caused it. Each subscriber gets
/// its own queue, so a slow consumer - say the SMS gateway timing out in Step 8 - cannot hold
/// up the live queue updates of Step 5.
///
/// It is deliberately NOT durable: if the process dies, queued events are gone. Anything that
/// must survive a restart (escalation checks, notification retries) is a Hangfire job in
/// PostgreSQL instead. This bus is for "tell whoever is listening right now".
/// </summary>
public interface ITicketEventBus
{
    void Publish(TicketChanged change);

    /// <summary>A private queue of every event published from now on.</summary>
    ChannelReader<TicketChanged> Subscribe(string subscriberName);
}

public class TicketEventBus : ITicketEventBus
{
    private readonly object _gate = new();
    private readonly List<(string Name, Channel<TicketChanged> Channel)> _subscribers = new();
    private readonly ILogger<TicketEventBus> _log;

    public TicketEventBus(ILogger<TicketEventBus> log) => _log = log;

    public ChannelReader<TicketChanged> Subscribe(string subscriberName)
    {
        // Unbounded: a burst of events must never make Publish wait. The demo produces a
        // handful per minute; a real district a few per second at most.
        var channel = Channel.CreateUnbounded<TicketChanged>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });

        lock (_gate) _subscribers.Add((subscriberName, channel));
        _log.LogDebug("Event bus: {Subscriber} subscribed", subscriberName);
        return channel.Reader;
    }

    public void Publish(TicketChanged change)
    {
        (string Name, Channel<TicketChanged> Channel)[] targets;
        lock (_gate) targets = _subscribers.ToArray();

        foreach (var (name, channel) in targets)
        {
            if (!channel.Writer.TryWrite(change))
            {
                _log.LogWarning("Event bus: {Subscriber} did not accept {Kind} for {TicketNo}",
                    name, change.Kind, change.TicketNo);
            }
        }
    }
}

/// <summary>
/// The first subscriber: writes every event to the log.
///
/// Step 8 adds the real notification service beside it (chat bubble, Web Push, SMS) and
/// Step 5 adds the SignalR broadcaster. Both will be more subscribers on the same bus; this
/// one stays, because a plain log line is what you want when a jury demo goes wrong.
/// </summary>
public class TicketEventLogService : BackgroundService
{
    private readonly ChannelReader<TicketChanged> _reader;
    private readonly ILogger<TicketEventLogService> _log;

    public TicketEventLogService(ITicketEventBus bus, ILogger<TicketEventLogService> log)
    {
        // Subscribe in the constructor, not in ExecuteAsync, so nothing published during
        // startup can slip past before the loop begins.
        _reader = bus.Subscribe("event-log");
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var e in _reader.ReadAllAsync(stoppingToken))
            {
                _log.LogInformation(
                    "EVENT {Kind} {TicketNo} {From}->{To} stage={Stage} L{Level} notify: officers={Officers} citizen={Citizen} template={Template}",
                    e.Kind, e.TicketNo, e.FromStatus, e.ToStatus, e.SlaStage, e.EscalationLevel,
                    e.NotifyOfficerIds.Count, e.NotifyCitizen, e.TemplateKey ?? "-");
            }
        }
        catch (OperationCanceledException)
        {
            // normal shutdown
        }
    }
}
