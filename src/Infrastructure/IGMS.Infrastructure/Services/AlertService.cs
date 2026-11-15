using IGMS.Application.DTOs;
using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using IGMS.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace IGMS.Infrastructure.Services;

/// <summary>
/// Evaluates sustained telemetry breaches and records one open alert per rule and device.
/// Thresholds are configuration defaults; the low soil-moisture warning uses a parcel's
/// configured irrigation threshold when the reporting device is assigned to that parcel.
/// </summary>
public sealed class AlertService : IAlertService
{
    private readonly IGMSDbContext _db;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AlertService> _logger;
    private readonly NotificationUpdates _notificationUpdates;

    public AlertService(IGMSDbContext db, IConfiguration configuration, ILogger<AlertService> logger,
        NotificationUpdates notificationUpdates)
        => (_db, _configuration, _logger, _notificationUpdates) = (db, configuration, logger, notificationUpdates);

    public async Task EvaluateAndAlertAsync(TelemetryDto telemetry, CancellationToken cancellationToken = default)
    {
        var duration = TimeSpan.FromMinutes(GetValue("AlertRules:SustainMinutes", 10));
        var device = await _db.Devices.AsNoTracking()
            .FirstOrDefaultAsync(d => d.DeviceCode == telemetry.DeviceId && d.GardenId == telemetry.GardenId && !d.IsDeleted, cancellationToken);
        if (device is null) return;

        var lowSoilWarning = GetValue("AlertRules:SoilMoisture:LowWarning", 65d);
        if (device.ParcelId.HasValue)
        {
            lowSoilWarning = await _db.Parcels.AsNoTracking()
                .Where(p => p.Id == device.ParcelId.Value && p.GardenId == telemetry.GardenId && !p.IsDeleted)
                .Select(p => (double?)p.IrrigationThreshold)
                .FirstOrDefaultAsync(cancellationToken) ?? lowSoilWarning;
        }

        var rules = new[]
        {
            Rule("SoilMoistureLow", "Soil moisture is below the irrigation threshold", Metric.SoilMoisture, telemetry.SoilMoisture, "%", lowSoilWarning, GetValue("AlertRules:SoilMoisture:LowCritical", 50d), value => value < lowSoilWarning, value => value < GetValue("AlertRules:SoilMoisture:LowCritical", 50d)),
            Rule("SoilMoistureHigh", "Soil moisture is above the safe range", Metric.SoilMoisture, telemetry.SoilMoisture, "%", GetValue("AlertRules:SoilMoisture:HighWarning", 85d), GetValue("AlertRules:SoilMoisture:HighCritical", 90d), value => value > GetValue("AlertRules:SoilMoisture:HighWarning", 85d), value => value > GetValue("AlertRules:SoilMoisture:HighCritical", 90d)),
            Rule("AirTemperatureLow", "Air temperature is below the safe range", Metric.AirTemperature, telemetry.AirTemp, "°C", GetValue("AlertRules:AirTemperature:LowWarning", 15d), GetValue("AlertRules:AirTemperature:LowCritical", 10d), value => value < GetValue("AlertRules:AirTemperature:LowWarning", 15d), value => value < GetValue("AlertRules:AirTemperature:LowCritical", 10d)),
            Rule("AirTemperatureHigh", "Air temperature is above the safe range", Metric.AirTemperature, telemetry.AirTemp, "°C", GetValue("AlertRules:AirTemperature:HighWarning", 22d), GetValue("AlertRules:AirTemperature:HighCritical", 25d), value => value > GetValue("AlertRules:AirTemperature:HighWarning", 22d), value => value > GetValue("AlertRules:AirTemperature:HighCritical", 25d)),
            Rule("AirHumidityLow", "Relative humidity is below the safe range", Metric.AirHumidity, telemetry.AirHumidity, "%", GetValue("AlertRules:AirHumidity:LowWarning", 75d), GetValue("AlertRules:AirHumidity:LowCritical", 65d), value => value < GetValue("AlertRules:AirHumidity:LowWarning", 75d), value => value < GetValue("AlertRules:AirHumidity:LowCritical", 65d)),
            Rule("AirHumidityHigh", "Relative humidity is above the safe range", Metric.AirHumidity, telemetry.AirHumidity, "%", GetValue("AlertRules:AirHumidity:HighWarning", 95d), GetValue("AlertRules:AirHumidity:HighCritical", 98d), value => value > GetValue("AlertRules:AirHumidity:HighWarning", 95d), value => value > GetValue("AlertRules:AirHumidity:HighCritical", 98d)),
            Rule("LightLow", "Canopy light is below the safe range", Metric.Light, telemetry.LightLux, "lux", GetValue("AlertRules:Light:LowWarning", 1000d), GetValue("AlertRules:Light:LowCritical", 500d), value => value < GetValue("AlertRules:Light:LowWarning", 1000d), value => value < GetValue("AlertRules:Light:LowCritical", 500d)),
            Rule("LightHigh", "Canopy light is above the safe range", Metric.Light, telemetry.LightLux, "lux", GetValue("AlertRules:Light:HighWarning", 3000d), GetValue("AlertRules:Light:HighCritical", 5000d), value => value > GetValue("AlertRules:Light:HighWarning", 3000d), value => value > GetValue("AlertRules:Light:HighCritical", 5000d)),
            Rule("BatteryLow", "Device battery is low", Metric.Battery, telemetry.BatteryPct, "%", GetValue("AlertRules:Battery:Warning", 30d), GetValue("AlertRules:Battery:Critical", 15d), value => value < GetValue("AlertRules:Battery:Warning", 30d), value => value < GetValue("AlertRules:Battery:Critical", 15d)),
            Rule("RssiWeak", "Device radio signal is weak", Metric.Rssi, telemetry.RssiDbm, "dBm", GetValue("AlertRules:Rssi:Warning", -75d), GetValue("AlertRules:Rssi:Critical", -85d), value => value < GetValue("AlertRules:Rssi:Warning", -75d), value => value < GetValue("AlertRules:Rssi:Critical", -85d))
        };

        foreach (var rule in rules.Where(rule => rule.IsBreached(rule.Value)))
        {
            if (await IsSustainedAsync(telemetry, duration, rule, cancellationToken))
            {
                await CreateIfNotOpenAsync(telemetry, rule, cancellationToken);
            }
        }
    }

    public async Task<IEnumerable<AlertDto>> GetActiveAlertsAsync(int gardenId, CancellationToken cancellationToken = default)
        => await _db.AlertLogs.AsNoTracking()
            .Where(alert => alert.GardenId == gardenId && !alert.IsAcknowledged && !alert.IsDeleted)
            .OrderByDescending(alert => alert.TriggeredAt)
            .Select(alert => new AlertDto
            {
                DeviceId = alert.DeviceId,
                GardenId = alert.GardenId,
                AlertType = alert.AlertType,
                Message = alert.Message,
                Severity = alert.Severity,
                TriggeredAt = alert.TriggeredAt
            })
            .ToListAsync(cancellationToken);

    public async Task AcknowledgeAlertAsync(long alertId, CancellationToken cancellationToken = default)
    {
        var alert = await _db.AlertLogs.FirstOrDefaultAsync(alert => alert.Id == alertId && !alert.IsDeleted, cancellationToken);
        if (alert is null || alert.IsAcknowledged) return;
        alert.IsAcknowledged = true;
        alert.AcknowledgedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task<bool> IsSustainedAsync(TelemetryDto telemetry, TimeSpan duration, AlertRule rule, CancellationToken cancellationToken)
    {
        var start = telemetry.Timestamp - duration;
        var values = await _db.TelemetryLogs.AsNoTracking()
            .Where(reading => reading.GardenId == telemetry.GardenId && reading.DeviceId == telemetry.DeviceId && reading.ParcelId == telemetry.ParcelId && reading.Timestamp >= start && reading.Timestamp <= telemetry.Timestamp)
            .OrderBy(reading => reading.Timestamp)
            .ToListAsync(cancellationToken);

        // A reading close to the beginning of the window proves the breach was sustained;
        // otherwise one delayed packet must not create an alert.
        if (values.Count == 0 || values[0].Timestamp > start.AddMinutes(1)) return false;

        return values.All(reading => rule.IsBreached(GetMetricValue(reading, rule.Metric)));
    }

    private static double GetMetricValue(TelemetryLog reading, Metric metric) => metric switch
    {
        Metric.SoilMoisture => reading.SoilMoisture,
        Metric.AirTemperature => reading.AirTemp,
        Metric.AirHumidity => reading.AirHumidity,
        Metric.Light => reading.LightLux,
        Metric.Battery => reading.BatteryPct,
        Metric.Rssi => reading.RssiDbm,
        _ => throw new ArgumentOutOfRangeException(nameof(metric))
    };

    private async Task CreateIfNotOpenAsync(TelemetryDto telemetry, AlertRule rule, CancellationToken cancellationToken)
    {
        var isCritical = rule.IsCritical(rule.Value);
        var exists = await _db.AlertLogs.AnyAsync(alert =>
            alert.GardenId == telemetry.GardenId && alert.DeviceId == telemetry.DeviceId && alert.ParcelId == telemetry.ParcelId
            && alert.AlertType == rule.Type && !alert.IsAcknowledged && !alert.IsDeleted
            && (!isCritical || alert.Severity == "Critical"), cancellationToken);
        if (exists) return;

        var severity = isCritical ? "Critical" : "Warning";
        var recipients = await _db.AddAlertWithNotificationsAsync(new AlertLog
        {
            GardenId = telemetry.GardenId,
            ParcelId = telemetry.ParcelId,
            DeviceId = telemetry.DeviceId,
            AlertType = rule.Type,
            Severity = severity,
            Message = $"{rule.Description}: {rule.Value:F1}{rule.Unit}. Warning threshold: {rule.WarningThreshold:F1}{rule.Unit}; critical threshold: {rule.CriticalThreshold:F1}{rule.Unit}.",
            TriggeredAt = telemetry.Timestamp,
            CreatedAt = DateTime.UtcNow
        }, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        await _notificationUpdates.PublishAsync(recipients);
        _logger.LogWarning("Created {Severity} alert {AlertType} for device {DeviceId} in garden {GardenId}", severity, rule.Type, telemetry.DeviceId, telemetry.GardenId);
    }

    private AlertRule Rule(string type, string description, Metric metric, double value, string unit, double warningThreshold, double criticalThreshold, Func<double, bool> isBreached, Func<double, bool> isCritical)
        => new(type, description, metric, value, unit, warningThreshold, criticalThreshold, isBreached, isCritical);

    private T GetValue<T>(string key, T fallback) where T : struct
        => _configuration.GetValue<T?>(key) ?? fallback;

    private enum Metric { SoilMoisture, AirTemperature, AirHumidity, Light, Battery, Rssi }
    private sealed record AlertRule(string Type, string Description, Metric Metric, double Value, string Unit, double WarningThreshold, double CriticalThreshold, Func<double, bool> IsBreached, Func<double, bool> IsCritical);
}
