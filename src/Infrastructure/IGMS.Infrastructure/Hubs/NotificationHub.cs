using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace IGMS.Infrastructure.Hubs;

[Authorize(Roles = "SystemAdmin,FarmManager,Farmer")]
public sealed class NotificationHub : Hub<INotificationClient>
{
    public const string Route = "/hubs/notifications";
}

public sealed record ScopeChangedNotification(string Reason, string Message, bool ForceLogout = false);

public interface INotificationClient
{
    Task NotificationsChanged();
    Task ScopeChanged(ScopeChangedNotification payload);
}
