using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging;
#if ANDROID
using Plugin.Firebase.CloudMessaging;
using Plugin.Firebase.CloudMessaging.EventArgs;
#endif

namespace IGMS.MobileApp.Services;

/// <summary>
/// Registers this app installation's FCM token with the signed-in IGMS account.
/// </summary>
public sealed class PushRegistrationService(HttpClient httpClient, ILogger<PushRegistrationService> logger)
{
    private const string InstallationIdKey = "push_installation_id";
    public const string PendingAlertIdKey = "pending_push_alert_id";
    public static event Action<long>? AlertTapped;
    private readonly SemaphoreSlim _registrationLock = new(1, 1);
#if ANDROID
    private bool _tokenChangeSubscribed;
#endif

    public async Task RegisterCurrentDeviceAsync(CancellationToken cancellationToken = default)
    {
        if (!Preferences.Default.Get("igms-notifications-enabled", true)) return;
#if ANDROID
        try
        {
            var permission = await Permissions.CheckStatusAsync<Permissions.PostNotifications>();
            if (permission != PermissionStatus.Granted)
                permission = await Permissions.RequestAsync<Permissions.PostNotifications>();
            if (permission != PermissionStatus.Granted) return;

            var messaging = CrossFirebaseCloudMessaging.Current;
            if (!_tokenChangeSubscribed)
            {
                messaging.TokenChanged += OnTokenChanged;
                messaging.NotificationTapped += OnNotificationTapped;
                _tokenChangeSubscribed = true;
            }

            await messaging.CheckIfValidAsync();
            var token = await messaging.GetTokenAsync();
            if (string.IsNullOrWhiteSpace(token)) return;

            await RegisterTokenAsync(token, cancellationToken);
        }
        catch (Exception exception)
        {
            // Push setup must not prevent an otherwise successful sign-in.
            logger.LogWarning(exception, "Could not register this Android installation for push notifications.");
        }
#else
        await Task.CompletedTask;
#endif
    }

    public async Task UnregisterCurrentDeviceAsync(string accessToken, CancellationToken cancellationToken = default)
    {
        await _registrationLock.WaitAsync(cancellationToken);
        try
        {
            var installationId = await SecureStorage.Default.GetAsync(InstallationIdKey);
            if (!Guid.TryParse(installationId, out var parsedInstallationId)) return;

            using var request = new HttpRequestMessage(HttpMethod.Delete,
                $"api/notifications/devices/{parsedInstallationId:D}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var response = await httpClient.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
        }
        catch (Exception exception)
        {
            // The account is still signed out locally if the server cannot be reached.
            logger.LogWarning(exception, "Could not unregister this installation during sign-out.");
        }
        finally
        {
            _registrationLock.Release();
        }
    }

#if ANDROID
    private void OnTokenChanged(object? sender, FCMTokenChangedEventArgs eventArgs)
        => _ = RegisterTokenAsync(eventArgs.Token, CancellationToken.None);

    private void OnNotificationTapped(object? sender, FCMNotificationTappedEventArgs eventArgs)
    {
        if (eventArgs.Notification.Data is not { } data ||
            !data.TryGetValue("alertId", out var alertId) ||
            !long.TryParse(alertId, out var parsedAlertId) || parsedAlertId <= 0)
            return;

        Preferences.Default.Set(PendingAlertIdKey, parsedAlertId);
        AlertTapped?.Invoke(parsedAlertId);
    }
#endif

    private async Task RegisterTokenAsync(string token, CancellationToken cancellationToken)
    {
        await _registrationLock.WaitAsync(cancellationToken);
        try
        {
            // A token callback may have been queued before the user disabled notifications.
            // Check after taking the lock so it cannot re-register after an unregister completes.
            if (!Preferences.Default.Get("igms-notifications-enabled", true)) return;

            var accessToken = await SecureStorage.Default.GetAsync("access_token");
            if (string.IsNullOrWhiteSpace(accessToken)) return;

            var installationId = await GetOrCreateInstallationIdAsync();
            using var request = new HttpRequestMessage(HttpMethod.Put,
                $"api/notifications/devices/{installationId}")
            {
                Content = JsonContent.Create(new { Platform = "Android", PushToken = token })
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var response = await httpClient.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not send this installation's push registration to IGMS.");
        }
        finally
        {
            _registrationLock.Release();
        }
    }

    private static async Task<string> GetOrCreateInstallationIdAsync()
    {
        var existing = await SecureStorage.Default.GetAsync(InstallationIdKey);
        if (Guid.TryParse(existing, out var parsed)) return parsed.ToString("D");

        var installationId = Guid.NewGuid().ToString("D");
        await SecureStorage.Default.SetAsync(InstallationIdKey, installationId);
        return installationId;
    }
}
