using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;

namespace IGMS.Infrastructure.Hubs;

/// <summary>
/// SignalR hub for real-time telemetry streaming to Web and Mobile clients.
/// Clients join garden-specific groups to receive targeted updates.
/// </summary>
public class TelemetryHub : Hub
{
    private readonly ILogger<TelemetryHub> _logger;

    public TelemetryHub(ILogger<TelemetryHub> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Allows a client to join a garden-specific group for receiving telemetry.
    /// </summary>
    public async Task JoinGardenGroup(string gardenId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, $"garden_{gardenId}");
        _logger.LogInformation("Client {ConnectionId} joined garden group {GardenId}", Context.ConnectionId, gardenId);
    }

    /// <summary>
    /// Allows a client to leave a garden-specific group.
    /// </summary>
    public async Task LeaveGardenGroup(string gardenId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"garden_{gardenId}");
        _logger.LogInformation("Client {ConnectionId} left garden group {GardenId}", Context.ConnectionId, gardenId);
    }

    public override async Task OnConnectedAsync()
    {
        _logger.LogInformation("Client connected: {ConnectionId}", Context.ConnectionId);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        _logger.LogInformation("Client disconnected: {ConnectionId}", Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }
}
