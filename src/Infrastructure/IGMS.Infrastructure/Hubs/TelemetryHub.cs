using Microsoft.AspNetCore.Authorization;
using IGMS.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using System.Security.Claims;

namespace IGMS.Infrastructure.Hubs;

/// <summary>
/// SignalR hub for real-time telemetry streaming to Web and Mobile clients.
/// Clients join garden-specific groups to receive targeted updates.
/// </summary>
[Authorize(Roles = "SystemAdmin,FarmManager,Farmer")]
public class TelemetryHub : Hub
{
    private readonly ILogger<TelemetryHub> _logger;
    private readonly IGMSDbContext _dbContext;

    public TelemetryHub(ILogger<TelemetryHub> logger, IGMSDbContext dbContext)
    {
        _logger = logger;
        _dbContext = dbContext;
    }

    /// <summary>
    /// Allows a client to join a garden-specific group for receiving telemetry.
    /// </summary>
    public async Task JoinGardenGroup(string gardenId)
    {
        if (!await CanAccessGardenAsync(gardenId))
            throw new HubException("You are not assigned to this garden.");
        await Groups.AddToGroupAsync(Context.ConnectionId, $"garden_{gardenId}");
        _logger.LogInformation("Client {ConnectionId} joined garden group {GardenId}", Context.ConnectionId, gardenId);
    }

    /// <summary>
    /// Allows a client to leave a garden-specific group.
    /// </summary>
    public async Task LeaveGardenGroup(string gardenId)
    {
        if (!await CanAccessGardenAsync(gardenId))
            throw new HubException("You are not assigned to this garden.");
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

    private async Task<bool> CanAccessGardenAsync(string gardenId)
    {
        if (Context.User?.IsInRole("SystemAdmin") == true) return true;
        if (!int.TryParse(gardenId, out var id)) return false;
        var userId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var assignedGardenId = int.TryParse(Context.User?.FindFirst("garden_id")?.Value, out var assigned) ? assigned : (int?)null;
        return await _dbContext.Gardens.AnyAsync(g => g.Id == id && !g.IsDeleted &&
            ((assignedGardenId.HasValue && assignedGardenId.Value == g.Id) || (userId != null && g.CreatedBy == userId)));
    }
}
