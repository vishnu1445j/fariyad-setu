using FariyadSetu.Api.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace FariyadSetu.Api.Services;

/// <summary>
/// Live updates for the officer queue (CLAUDE.md section 8, screen 1), at /hubs/tickets.
///
/// One-way: the server tells connected officers "ticket X changed" and the browser re-fetches
/// its own queue. The message carries the ticket id, number and what kind of change it was -
/// never the complaint text, a name or a mobile number - so it does not matter that every
/// signed-in officer receives every ping. What they can SEE is still decided by the queue
/// endpoint, which applies their jurisdiction.
/// </summary>
[Authorize]
public class TicketHub : Hub
{
    public const string Path = "/hubs/tickets";
    public const string TicketChangedMethod = "ticketChanged";
}

/// <summary>The ping itself. Ids and codes only.</summary>
public record TicketPing(
    Guid TicketId,
    string TicketNo,
    string Kind,
    string? ToStatus,
    string SlaStage,
    int EscalationLevel,
    DateTimeOffset At);

/// <summary>
/// A second subscriber on the in-process event bus (the first writes the log). Turns every
/// ticket change into a SignalR ping. If no browser is connected, the ping goes nowhere -
/// which is fine, the queue is fetched fresh whenever a page opens.
/// </summary>
public class TicketHubBroadcaster : BackgroundService
{
    private readonly System.Threading.Channels.ChannelReader<TicketChanged> _reader;
    private readonly IHubContext<TicketHub> _hub;
    private readonly ILogger<TicketHubBroadcaster> _log;

    public TicketHubBroadcaster(ITicketEventBus bus, IHubContext<TicketHub> hub, ILogger<TicketHubBroadcaster> log)
    {
        _reader = bus.Subscribe("signalr");
        _hub = hub;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var e in _reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await _hub.Clients.All.SendAsync(TicketHub.TicketChangedMethod, new TicketPing(
                        e.TicketId, e.TicketNo, e.Kind, e.ToStatus?.ToString(),
                        e.SlaStage.ToString(), e.EscalationLevel, e.At), stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // A broken connection must not stop pings to everyone else.
                    _log.LogWarning(ex, "Could not broadcast {Kind} for {TicketNo}", e.Kind, e.TicketNo);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // normal shutdown
        }
    }
}
