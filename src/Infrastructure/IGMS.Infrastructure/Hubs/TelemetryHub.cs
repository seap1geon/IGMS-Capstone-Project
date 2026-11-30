using System.Security.Claims;
using IGMS.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace IGMS.Infrastructure.Hubs;

[Authorize(Roles = "SystemAdmin,FarmManager,Farmer")]
public class TelemetryHub(IGMSDbContext db, TelemetrySubscriptions subscriptions) : Hub
{
    public async Task JoinGardenGroup(string gardenId)
    {
        if (!int.TryParse(gardenId, out var id) || Context.User is not { } user ||
            !await TelemetrySubscriptions.CanJoinAsync(db, user, id, Context.ConnectionAborted))
            throw new HubException("Bạn chưa được phân công vào vườn này.");

        subscriptions.Join(Context.ConnectionId, id);
    }

    public Task LeaveGardenGroup(string gardenId)
    {
        if (int.TryParse(gardenId, out var id))
            subscriptions.Leave(Context.ConnectionId, id);
        return Task.CompletedTask;
    }

    public override async Task OnConnectedAsync()
    {
        if (Context.User is { } user)
        {
            var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
            var gardenId = await db.Users.Where(u => u.Id == userId).Select(u => u.AssignedGardenId)
                .SingleOrDefaultAsync(Context.ConnectionAborted);
            subscriptions.Connect(Context.ConnectionId, user);
            if (gardenId.HasValue && await TelemetrySubscriptions.CanJoinAsync(db, user, gardenId.Value, Context.ConnectionAborted))
                subscriptions.Join(Context.ConnectionId, gardenId.Value);
        }
        await base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        subscriptions.Disconnect(Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }
}
