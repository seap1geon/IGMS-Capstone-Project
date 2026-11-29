using IGMS.Domain.Entities;
using IGMS.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace IGMS.Infrastructure.Services;

/// <summary>Creates one open alert when an active device has not sent telemetry within the configured interval.</summary>
public sealed class DeviceOfflineMonitorService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<DeviceOfflineMonitorService> _logger;
    private readonly NotificationUpdates _notificationUpdates;

    public DeviceOfflineMonitorService(IServiceScopeFactory scopeFactory, IConfiguration configuration,
        ILogger<DeviceOfflineMonitorService> logger, NotificationUpdates notificationUpdates)
        => (_scopeFactory, _configuration, _logger, _notificationUpdates) = (scopeFactory, configuration, logger, notificationUpdates);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await CheckDevicesAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
            catch (Exception exception) { _logger.LogError(exception, "Unable to evaluate offline devices"); }
        }
    }

    private async Task CheckDevicesAsync(CancellationToken cancellationToken)
    {
        var offlineAfter = TimeSpan.FromMinutes(_configuration.GetValue("AlertRules:DeviceOfflineAfterMinutes", 15));
        var now = DateTime.UtcNow;
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IGMSDbContext>();
        var devices = await db.Devices.AsNoTracking()
            .Where(device => device.Status == "Active" && !device.IsDeleted && !device.Garden.IsDeleted
                && !device.DeviceCode.StartsWith(DemoDevice.CodePrefix))
            .Select(device => new
            {
                device.DeviceCode,
                device.GardenId,
                device.ParcelId,
                LastReading = db.TelemetryLogs.Where(reading => reading.GardenId == device.GardenId && reading.DeviceId == device.DeviceCode)
                    .Max(reading => (DateTime?)reading.Timestamp)
            })
            .ToListAsync(cancellationToken);

        var recipients = new HashSet<string>(StringComparer.Ordinal);
        foreach (var device in devices.Where(device => !device.LastReading.HasValue || now - device.LastReading.Value > offlineAfter))
        {
            var exists = await db.AlertLogs.AnyAsync(alert => alert.GardenId == device.GardenId && alert.DeviceId == device.DeviceCode && alert.ParcelId == device.ParcelId && alert.AlertType == "DeviceOffline" && !alert.IsAcknowledged && !alert.IsDeleted, cancellationToken);
            if (exists) continue;

            var deviceRecipients = await db.AddAlertWithNotificationsAsync(new AlertLog
            {
                GardenId = device.GardenId,
                ParcelId = device.ParcelId,
                DeviceId = device.DeviceCode,
                AlertType = "DeviceOffline",
                Severity = "Critical",
                Message = device.LastReading.HasValue
                    ? $"Device has not sent telemetry for more than {offlineAfter.TotalMinutes:F0} minutes. Last reading: {device.LastReading.Value:O}."
                    : $"Device has not sent any telemetry for more than {offlineAfter.TotalMinutes:F0} minutes.",
                TriggeredAt = now,
                CreatedAt = now
            }, cancellationToken);
            recipients.UnionWith(deviceRecipients);
            _logger.LogWarning("Created offline alert for device {DeviceId} in garden {GardenId}", device.DeviceCode, device.GardenId);
        }

        await db.SaveChangesAsync(cancellationToken);
        await _notificationUpdates.PublishAsync(recipients.ToArray());
    }
}
