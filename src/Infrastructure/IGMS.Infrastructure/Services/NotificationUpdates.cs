using IGMS.Infrastructure.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;

namespace IGMS.Infrastructure.Services;

public sealed class NotificationUpdates(
    IHubContext<NotificationHub, INotificationClient> hub,
    ILogger<NotificationUpdates> logger)
{
    public async Task PublishAsync(IReadOnlyList<string> recipients)
    {
        if (recipients.Count == 0) return;

        try
        {
            await hub.Clients.Users(recipients).NotificationsChanged();
        }
        catch (Exception error)
        {
            // The inbox has already been saved. Clients can recover by refreshing it.
            logger.LogWarning(error, "Unable to send the notification inbox update");
        }
    }
}
