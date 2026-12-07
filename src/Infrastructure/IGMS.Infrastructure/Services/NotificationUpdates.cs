using IGMS.Infrastructure.Hubs;
using IGMS.Persistence;
using Microsoft.Extensions.DependencyInjection;
using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Text;
using System.Globalization;

namespace IGMS.Infrastructure.Services;

public sealed class NotificationUpdates(
    IHubContext<NotificationHub, INotificationClient> hub,
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<NotificationUpdates> logger)
{
    private const string FirebaseAppName = "igms-push";

    public async Task PublishAsync(IReadOnlyList<string> recipients, long? alertId = null)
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

        await SendPushesAsync(recipients, alertId);
    }

    /// <summary>Gửi tín hiệu SignalR NotificationsChanged (không đẩy FCM push) để làm mới danh sách cảnh báo/bệnh hại realtime.</summary>
    public async Task PublishInboxRefreshAsync(IReadOnlyList<string> recipients)
    {
        var distinct = recipients
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (distinct.Count == 0) return;

        try
        {
            await hub.Clients.Users(distinct).NotificationsChanged();
        }
        catch (Exception error)
        {
            logger.LogWarning(error, "Unable to send the notification inbox refresh signal");
        }
    }

    public async Task PublishScopeChangedAsync(
        IReadOnlyList<string> recipients,
        string reason,
        string message,
        bool forceLogout = false)
    {
        var distinct = recipients
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (distinct.Count == 0) return;

        try
        {
            var payload = new ScopeChangedNotification(
                string.IsNullOrWhiteSpace(reason) ? "scope_changed" : reason.Trim(),
                message?.Trim() ?? string.Empty,
                forceLogout);
            await hub.Clients.Users(distinct).ScopeChanged(payload);
            await hub.Clients.Users(distinct).NotificationsChanged();
        }
        catch (Exception error)
        {
            logger.LogWarning(error, "Unable to send scope-changed SignalR update ({Reason}) to {Count} users", reason, distinct.Count);
        }
    }

    private async Task SendPushesAsync(IReadOnlyList<string> recipients, long? alertId)
    {
        var app = GetFirebaseApp();
        if (app is null) return;

        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IGMSDbContext>();
        var alert = alertId.HasValue
            ? await db.AlertLogs.AsNoTracking()
                .Where(item => item.Id == alertId.Value && !item.IsDeleted)
                .Select(item => new AlertPushDetails(item.AlertType, item.Severity,
                    item.Garden.Name, item.DeviceId, item.GardenId, item.ParcelId))
                .SingleOrDefaultAsync()
            : null;
        var pushContent = alert is null
            ? new PushContent("Cập nhật cảnh báo", "Một cảnh báo vườn đã được cập nhật. Mở IGMS để xem chi tiết.")
            : await BuildPushContentAsync(db, alert);
        var devices = await db.PushDevices
            .Where(device => device.IsActive && recipients.Contains(device.UserId))
            .Select(device => new { device.Id, device.PushToken })
            .ToListAsync();

        foreach (var device in devices)
        {
            try
            {
                await FirebaseMessaging.GetMessaging(app).SendAsync(new Message
                {
                    Token = device.PushToken,
                    Notification = new Notification
                    {
                        Title = pushContent.Title,
                        Body = pushContent.Body
                    },
                    Data = new Dictionary<string, string>
                    {
                        ["type"] = "alert",
                        ["alertId"] = alertId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty
                    }
                });
            }
            catch (FirebaseMessagingException error) when
                (error.MessagingErrorCode is MessagingErrorCode.Unregistered or MessagingErrorCode.InvalidArgument)
            {
                await db.PushDevices.Where(item => item.Id == device.Id)
                    .ExecuteUpdateAsync(update => update
                        .SetProperty(item => item.IsActive, false)
                        .SetProperty(item => item.UpdatedAt, DateTime.UtcNow));
                logger.LogInformation("Disabled an invalid push registration {PushDeviceId}", device.Id);
            }
            catch (Exception error)
            {
                // Alert and inbox data are already persisted; push failure must not interrupt telemetry.
                logger.LogWarning(error, "Unable to send an IGMS push to registration {PushDeviceId}", device.Id);
            }
        }
    }

    private static async Task<PushContent> BuildPushContentAsync(IGMSDbContext db, AlertPushDetails alert)
    {
        var reading = string.IsNullOrWhiteSpace(alert.DeviceId)
            ? null
            : await db.TelemetryLogs.AsNoTracking()
                .Where(item => item.GardenId == alert.GardenId && item.DeviceId == alert.DeviceId &&
                    item.ParcelId == alert.ParcelId && !item.IsDeleted)
                .OrderByDescending(item => item.Timestamp)
                .Select(item => new AlertReading(item.SoilMoisture, item.AirTemp, item.AirHumidity,
                    item.LightLux, item.BatteryPct, item.RssiDbm))
                .FirstOrDefaultAsync();

        var title = $"{GetVietnameseAlertName(alert.AlertType)} · {GetVietnameseSeverity(alert.Severity)}";
        var device = string.IsNullOrWhiteSpace(alert.DeviceId) ? "Thiết bị" : $"Thiết bị {alert.DeviceId}";
        var detail = GetVietnameseReading(alert.AlertType, reading);
        var body = $"Vườn {alert.GardenName} · {device}";
        if (!string.IsNullOrWhiteSpace(detail)) body += $" · {detail}";
        body += ". Mở IGMS để xem chi tiết.";

        return new PushContent(title, body);
    }

    private static string GetVietnameseAlertName(string alertType) => alertType switch
    {
        "SoilMoistureLow" => "Độ ẩm đất thấp",
        "SoilMoistureHigh" => "Độ ẩm đất cao",
        "AirTemperatureLow" => "Nhiệt độ không khí thấp",
        "AirTemperatureHigh" => "Nhiệt độ không khí cao",
        "AirHumidityLow" => "Độ ẩm không khí thấp",
        "AirHumidityHigh" => "Độ ẩm không khí cao",
        "LightLow" => "Ánh sáng thấp",
        "LightHigh" => "Ánh sáng cao",
        "BatteryLow" => "Pin thiết bị yếu",
        "RssiWeak" => "Tín hiệu thiết bị yếu",
        "DeviceOffline" => "Thiết bị mất kết nối",
        _ => "Cảnh báo vườn mới"
    };

    private static string GetVietnameseSeverity(string severity) => severity switch
    {
        "Critical" => "Nghiêm trọng",
        "Info" => "Thông tin",
        _ => "Cảnh báo"
    };

    private static string? GetVietnameseReading(string alertType, AlertReading? reading)
    {
        if (reading is null) return null;
        var culture = CultureInfo.GetCultureInfo("vi-VN");
        return alertType switch
        {
            "SoilMoistureLow" or "SoilMoistureHigh" => $"Độ ẩm đất {reading.SoilMoisture.ToString("0.#", culture)}%",
            "AirTemperatureLow" or "AirTemperatureHigh" => $"Nhiệt độ {reading.AirTemp.ToString("0.#", culture)}°C",
            "AirHumidityLow" or "AirHumidityHigh" => $"Độ ẩm không khí {reading.AirHumidity.ToString("0.#", culture)}%",
            "LightLow" or "LightHigh" => $"Ánh sáng {reading.LightLux.ToString("0.#", culture)} lux",
            "BatteryLow" => $"Pin {reading.BatteryPct}%",
            "RssiWeak" => $"Tín hiệu {reading.RssiDbm} dBm",
            _ => null
        };
    }

    private sealed record AlertPushDetails(string AlertType, string Severity,
        string GardenName, string? DeviceId, int GardenId, int? ParcelId);
    private sealed record AlertReading(float SoilMoisture, float AirTemp, float AirHumidity,
        float LightLux, int BatteryPct, int RssiDbm);
    private sealed record PushContent(string Title, string Body);

    private FirebaseApp? GetFirebaseApp()
    {
        var serviceAccountJson = configuration["Firebase:ServiceAccountJson"];
        var serviceAccountPath = configuration["Firebase:ServiceAccountFile"];
        if (string.IsNullOrWhiteSpace(serviceAccountJson) && string.IsNullOrWhiteSpace(serviceAccountPath))
        {
            logger.LogDebug("Firebase push is not configured; SignalR notification updates remain enabled.");
            return null;
        }

        if (FirebaseApp.GetInstance(FirebaseAppName) is { } existing) return existing;

        try
        {
            GoogleCredential credential;
            if (!string.IsNullOrWhiteSpace(serviceAccountJson))
                credential = GoogleCredential.FromJson(serviceAccountJson);
            else
                credential = GoogleCredential.FromFile(serviceAccountPath!);

            var options = new AppOptions { Credential = credential };
            var projectId = configuration["Firebase:ProjectId"];
            if (!string.IsNullOrWhiteSpace(projectId)) options.ProjectId = projectId;
            return FirebaseApp.Create(options, FirebaseAppName);
        }
        catch (Exception error)
        {
            logger.LogError(error, "Firebase push configuration is invalid.");
            return null;
        }
    }
}
