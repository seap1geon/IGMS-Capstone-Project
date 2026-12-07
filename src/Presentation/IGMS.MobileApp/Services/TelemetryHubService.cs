using System.Collections.Concurrent;
using IGMS.MobileApp.Models;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Logging;

namespace IGMS.MobileApp.Services;

/// <summary>
/// Receives authorized live telemetry from WebAPI's SignalR hub.
/// MQTT credentials remain on the device and backend; the mobile client uses its JWT.
/// </summary>
public sealed class TelemetryHubService(
    HttpClient httpClient,
    AuthService authService,
    ILogger<TelemetryHubService> logger) : IAsyncDisposable
{
    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);
    private readonly ConcurrentDictionary<int, byte> _requestedGardenIds = new();
    private HubConnection? _connection;

    public event Action<TelemetryReading>? ReadingReceived;

    public bool IsConnected => _connection?.State == HubConnectionState.Connected;
    public HubConnectionState State => _connection?.State ?? HubConnectionState.Disconnected;

    /// <param name="gardenIds">
    /// Gardens the signed-in user may view. The hub checks each request server-side.
    /// Pass null or an empty collection for users whose assigned garden is joined by the hub.
    /// </param>
    public async Task StartAsync(IEnumerable<int>? gardenIds = null, CancellationToken cancellationToken = default)
    {
        await _lifecycleLock.WaitAsync(cancellationToken);
        try
        {
            var requestedIds = gardenIds?.Where(id => id > 0).Distinct().ToArray() ?? [];
            if (_connection?.State == HubConnectionState.Connected)
            {
                foreach (var previousId in _requestedGardenIds.Keys)
                {
                    if (!requestedIds.Contains(previousId))
                        await _connection.InvokeAsync("LeaveGardenGroup", previousId.ToString(), cancellationToken);
                }
            }

            _requestedGardenIds.Clear();
            foreach (var gardenId in requestedIds)
                _requestedGardenIds.TryAdd(gardenId, 0);

            _connection ??= CreateConnection();
            if (_connection.State == HubConnectionState.Disconnected)
                await _connection.StartAsync(cancellationToken);

            await JoinRequestedGardensAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not start the mobile telemetry SignalR connection.");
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
            _requestedGardenIds.Clear();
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
        var hubUri = new Uri(httpClient.BaseAddress!, "/hubs/telemetry");
        var connection = new HubConnectionBuilder()
            .WithUrl(hubUri, options => options.AccessTokenProvider = authService.GetAccessTokenAsync)
            .WithAutomaticReconnect([TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)])
            .Build();

        connection.On<TelemetryReading>("ReceiveTelemetry", reading => ReadingReceived?.Invoke(reading));
        connection.Reconnecting += async exception =>
        {
            // Refresh the JWT before reconnect attempts when the server closes an expired session.
            try
            {
                var token = await authService.RefreshAccessTokenAsync();
                if (string.IsNullOrWhiteSpace(token))
                    logger.LogWarning("SignalR reconnect could not obtain a refreshed access token.");
            }
            catch (Exception refreshException)
            {
                logger.LogWarning(refreshException, "Could not refresh the mobile session during SignalR reconnect.");
            }

            if (exception is not null)
                logger.LogInformation("Mobile telemetry SignalR connection is reconnecting.");
        };
        connection.Reconnected += async _ => await JoinRequestedGardensAsync();
        connection.Closed += exception =>
        {
            if (exception is not null)
                logger.LogWarning(exception, "Mobile telemetry SignalR connection closed.");
            return Task.CompletedTask;
        };

        return connection;
    }

    private async Task JoinRequestedGardensAsync(CancellationToken cancellationToken = default)
    {
        if (_connection?.State != HubConnectionState.Connected)
            return;

        foreach (var gardenId in _requestedGardenIds.Keys)
            await _connection.InvokeAsync("JoinGardenGroup", gardenId.ToString(), cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
            await _connection.DisposeAsync();
        _lifecycleLock.Dispose();
    }
}
