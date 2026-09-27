using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;

namespace IGMS.Infrastructure.Hubs;

/// <summary>
/// SignalR hub for real-time telemetry streaming to Web and Mobile clients.
/// Clients join garden-specific groups to receive targeted updates.
/// </summary>
[Authorize]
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
        var assignedGardenId = Context.User?.FindFirstValue("garden_id");
        if (!string.Equals(assignedGardenId, gardenId, StringComparison.Ordinal))
        {
            throw new HubException("You are not allowed to access this garden.");
        }
        await Groups.AddToGroupAsync(Context.ConnectionId, $"garden_{gardenId}");
        _logger.LogInformation("Client {ConnectionId} joined garden group {GardenId}", Context.ConnectionId, gardenId);
    }

    /// <summary>
    /// Allows a client to leave a garden-specific group.
    /// </summary>
    public async Task LeaveGardenGroup(string gardenId)
    {
        var assignedGardenId = Context.User?.FindFirstValue("garden_id");
        if (!string.Equals(assignedGardenId, gardenId, StringComparison.Ordinal))
        {
            throw new HubException("You are not allowed to access this garden.");
        }
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"garden_{gardenId}");
        _logger.LogInformation("Client {ConnectionId} left garden group {GardenId}", Context.ConnectionId, gardenId);
    }

    public override async Task OnConnectedAsync()
    {
        var assignedGardenId = Context.User?.FindFirstValue("garden_id");
        if (!string.IsNullOrWhiteSpace(assignedGardenId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"garden_{assignedGardenId}");
        }
        _logger.LogInformation("Client connected: {ConnectionId}", Context.ConnectionId);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        _logger.LogInformation("Client disconnected: {ConnectionId}", Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }
}
