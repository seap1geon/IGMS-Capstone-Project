using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Logging;

namespace IGMS.MobileApp.Services;

/// <summary>Receives authorized SignalR events for the signed-in user's notification inbox.</summary>
public sealed class NotificationHubService(
    HttpClient httpClient,
    AuthService authService,
    ILogger<NotificationHubService> logger) : IAsyncDisposable
{
    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);
    private HubConnection? _connection;

    public event Action? NotificationsChanged;

    public bool IsConnected => _connection?.State == HubConnectionState.Connected;

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycleLock.WaitAsync(cancellationToken);
        try
        {
            _connection ??= CreateConnection();
            if (_connection.State == HubConnectionState.Disconnected)
                await _connection.StartAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not start the mobile notifications SignalR connection.");
            throw;
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycleLock.WaitAsync(cancellationToken);
        try
        {
            if (_connection is { State: not HubConnectionState.Disconnected })
                await _connection.StopAsync(cancellationToken);
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    private HubConnection CreateConnection()
    {
        var hubUri = new Uri(httpClient.BaseAddress!, "/hubs/notifications");
        var connection = new HubConnectionBuilder()
            .WithUrl(hubUri, options => options.AccessTokenProvider = authService.GetAccessTokenAsync)
            .WithAutomaticReconnect([TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)])
            .Build();

        connection.On("NotificationsChanged", () => NotificationsChanged?.Invoke());
        connection.Reconnecting += async exception =>
        {
            try
            {
                var token = await authService.RefreshAccessTokenAsync();
                if (string.IsNullOrWhiteSpace(token))
                    logger.LogWarning("SignalR reconnect could not obtain a refreshed access token.");
            }
            catch (Exception refreshException)
            {
                logger.LogWarning(refreshException, "Could not refresh the mobile session during notifications SignalR reconnect.");
            }

            if (exception is not null)
                logger.LogInformation("Mobile notifications SignalR connection is reconnecting.");
        };
        connection.Closed += exception =>
        {
            if (exception is not null)
                logger.LogWarning(exception, "Mobile notifications SignalR connection closed.");
            return Task.CompletedTask;
        };

        return connection;
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
            await _connection.DisposeAsync();
        _lifecycleLock.Dispose();
    }
}
