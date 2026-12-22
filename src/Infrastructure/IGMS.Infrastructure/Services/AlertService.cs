using IGMS.Application.DTOs;
using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using IGMS.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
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
        var duration = TimeSpan.FromMinutes(Math.Max(1, GetValue("AlertRules:SustainMinutes", 10)));
        var maxGap = TimeSpan.FromSeconds(Math.Max(1, GetValue("AlertRules:MaxSampleGapSeconds", 60)));
        var maxAge = TimeSpan.FromSeconds(Math.Max(1, GetValue("AlertRules:MaxSampleAgeSeconds", 120)));
        var now = DateTime.UtcNow;
        if (telemetry.Timestamp < now - maxAge || telemetry.Timestamp > now.AddSeconds(30))
            return;

        var device = await _db.Devices.AsNoTracking()
            .Include(d => d.IrrigationRule)
            .FirstOrDefaultAsync(d => d.DeviceCode == telemetry.DeviceId && d.GardenId == telemetry.GardenId && !d.IsDeleted, cancellationToken);
        if (device is null) return;

        // 1. Tự động giải tỏa cảnh báo DeviceOffline nếu thiết bị gửi telemetry trở lại
        await AutoResolveDeviceOfflineAsync(telemetry, cancellationToken);

        var useProfiles = GetValue("AlertRules:UseParcelClimateProfiles", false);
        ParcelClimateProfile? activeProfile = null;
        if (useProfiles && telemetry.ClimateProfileId is int profileId && device.ParcelId is int parcelId)
        {
            var allowTrial = GetValue("AlertRules:AllowTrialClimateProfiles", false);
            activeProfile = await _db.ParcelClimateProfiles.AsNoTracking().SingleOrDefaultAsync(p =>
                p.Id == profileId && p.ParcelId == parcelId && p.Parcel.GardenId == telemetry.GardenId &&
                !p.Parcel.IsDeleted && p.EffectiveAt <= telemetry.Timestamp && (p.Approved || allowTrial), cancellationToken);
            if (activeProfile != null)
                await EvaluateProfileAsync(telemetry, activeProfile, cancellationToken);
        }

        var handledByProfile = activeProfile != null;

        // Ưu tiên ngưỡng độ ẩm đất theo quy tắc tưới đang bật (thiết bị -> lô -> ngưỡng mặc định của lô/cấu hình).
        double lowSoilWarning;
        double lowSoilCritical;
        double highSoilWarning;
        double highSoilCritical;

        (double Dry, double Wet)? activeSoilBand = null;
        if (device.IrrigationRule is { IsDeleted: false, IsEnabled: true } ownRule && ownRule.WetThreshold > ownRule.DryThreshold)
        {
            activeSoilBand = (ownRule.DryThreshold, ownRule.WetThreshold);
        }
        else if (device.ParcelId.HasValue)
        {
            var parcelRule = await _db.Devices.AsNoTracking()
                .Where(d => !d.IsDeleted && d.ParcelId == device.ParcelId.Value && d.GardenId == telemetry.GardenId
                    && d.IrrigationRule != null && !d.IrrigationRule.IsDeleted && d.IrrigationRule.IsEnabled
                    && d.IrrigationRule.WetThreshold > d.IrrigationRule.DryThreshold)
                .OrderBy(d => d.Id)
                .Select(d => new { d.IrrigationRule!.DryThreshold, d.IrrigationRule!.WetThreshold })
                .FirstOrDefaultAsync(cancellationToken);
            if (parcelRule != null)
                activeSoilBand = (parcelRule.DryThreshold, parcelRule.WetThreshold);
        }

        if (activeSoilBand is { } band)
        {
            lowSoilWarning = band.Dry;
            lowSoilCritical = Math.Max(0d, band.Dry - 10d);
            highSoilWarning = band.Wet;
            highSoilCritical = Math.Min(100d, band.Wet + 10d);
        }
        else
        {
            lowSoilWarning = GetValue("AlertRules:SoilMoisture:LowWarning", 65d);
            if (device.ParcelId.HasValue)
            {
                lowSoilWarning = await _db.Parcels.AsNoTracking()
                    .Where(p => p.Id == device.ParcelId.Value && p.GardenId == telemetry.GardenId && !p.IsDeleted)
                    .Select(p => (double?)p.IrrigationThreshold)
                    .FirstOrDefaultAsync(cancellationToken) ?? lowSoilWarning;
            }
            lowSoilCritical = Math.Min(GetValue("AlertRules:SoilMoisture:LowCritical", 50d), lowSoilWarning);
            highSoilWarning = GetValue("AlertRules:SoilMoisture:HighWarning", 85d);
            highSoilCritical = GetValue("AlertRules:SoilMoisture:HighCritical", 90d);
        }

        var rules = new[]
        {
            Rule("SoilMoistureLow", "Độ ẩm đất thấp hơn ngưỡng tưới", Metric.SoilMoisture, telemetry.SoilMoisture, "%", lowSoilWarning, lowSoilCritical, value => value < lowSoilWarning, value => value < lowSoilCritical),
            Rule("SoilMoistureHigh", "Độ ẩm đất vượt ngưỡng an toàn", Metric.SoilMoisture, telemetry.SoilMoisture, "%", highSoilWarning, highSoilCritical, value => value > highSoilWarning, value => value > highSoilCritical),
            Rule("AirTemperatureLow", "Nhiệt độ không khí thấp hơn ngưỡng an toàn", Metric.AirTemperature, telemetry.AirTemp, "°C", GetValue("AlertRules:AirTemperature:LowWarning", 15d), GetValue("AlertRules:AirTemperature:LowCritical", 10d), value => value < GetValue("AlertRules:AirTemperature:LowWarning", 15d), value => value < GetValue("AlertRules:AirTemperature:LowCritical", 10d)),
            Rule("AirTemperatureHigh", "Nhiệt độ không khí cao hơn ngưỡng an toàn", Metric.AirTemperature, telemetry.AirTemp, "°C", GetValue("AlertRules:AirTemperature:HighWarning", 22d), GetValue("AlertRules:AirTemperature:HighCritical", 25d), value => value > GetValue("AlertRules:AirTemperature:HighWarning", 22d), value => value > GetValue("AlertRules:AirTemperature:HighCritical", 25d)),
            Rule("AirHumidityLow", "Độ ẩm không khí thấp hơn ngưỡng an toàn", Metric.AirHumidity, telemetry.AirHumidity, "%", GetValue("AlertRules:AirHumidity:LowWarning", 75d), GetValue("AlertRules:AirHumidity:LowCritical", 65d), value => value < GetValue("AlertRules:AirHumidity:LowWarning", 75d), value => value < GetValue("AlertRules:AirHumidity:LowCritical", 65d)),
            Rule("AirHumidityHigh", "Độ ẩm không khí cao hơn ngưỡng an toàn", Metric.AirHumidity, telemetry.AirHumidity, "%", GetValue("AlertRules:AirHumidity:HighWarning", 95d), GetValue("AlertRules:AirHumidity:HighCritical", 98d), value => value > GetValue("AlertRules:AirHumidity:HighWarning", 95d), value => value > GetValue("AlertRules:AirHumidity:HighCritical", 98d)),
            Rule("LightLow", "Cường độ ánh sáng thấp hơn ngưỡng an toàn", Metric.Light, telemetry.LightLux, "lux", GetValue("AlertRules:Light:LowWarning", 1000d), GetValue("AlertRules:Light:LowCritical", 500d), value => value < GetValue("AlertRules:Light:LowWarning", 1000d), value => value < GetValue("AlertRules:Light:LowCritical", 500d)),
            Rule("LightHigh", "Cường độ ánh sáng cao hơn ngưỡng an toàn", Metric.Light, telemetry.LightLux, "lux", GetValue("AlertRules:Light:HighWarning", 3000d), GetValue("AlertRules:Light:HighCritical", 5000d), value => value > GetValue("AlertRules:Light:HighWarning", 3000d), value => value > GetValue("AlertRules:Light:HighCritical", 5000d)),
            Rule("BatteryLow", "Dung lượng pin thiết bị thấp", Metric.Battery, telemetry.BatteryPct, "%", GetValue("AlertRules:Battery:Warning", 30d), GetValue("AlertRules:Battery:Critical", 15d), value => value < GetValue("AlertRules:Battery:Warning", 30d), value => value < GetValue("AlertRules:Battery:Critical", 15d)),
            Rule("RssiWeak", "Tín hiệu sóng vô tuyến yếu", Metric.Rssi, telemetry.RssiDbm, "dBm", GetValue("AlertRules:Rssi:Warning", -75d), GetValue("AlertRules:Rssi:Critical", -85d), value => value < GetValue("AlertRules:Rssi:Warning", -75d), value => value < GetValue("AlertRules:Rssi:Critical", -85d))
        };

        // 2. Tự động giải tỏa các cảnh báo khi chỉ số đo đã quay lại ngưỡng an toàn
        await AutoResolveSafeMetricsAsync(telemetry, rules, handledByProfile, cancellationToken);

        var breached = rules
            .Where(rule => (!handledByProfile || !IsManagedByClimateProfile(rule.Type)) && rule.IsBreached(rule.Value))
            .ToArray();
        if (breached.Length == 0) return;

        var readings = await GetContinuousWindowAsync(telemetry, duration, maxGap, cancellationToken);
        if (readings.Count == 0) return;

        foreach (var rule in breached.Where(rule => readings.All(reading => rule.IsBreached(GetMetricValue(reading, rule.Metric)))))
        {
            var isCritical = readings.All(reading => rule.IsCritical(GetMetricValue(reading, rule.Metric)));
            await CreateIfNotOpenAsync(telemetry, rule, isCritical, cancellationToken);
        }
    }

    private async Task AutoResolveDeviceOfflineAsync(TelemetryDto telemetry, CancellationToken cancellationToken)
    {
        var offlineAlerts = await _db.AlertLogs
            .Where(a => a.GardenId == telemetry.GardenId && a.DeviceId == telemetry.DeviceId && a.ParcelId == telemetry.ParcelId && a.AlertType == "DeviceOffline" && !a.IsAcknowledged && !a.IsDeleted)
            .ToListAsync(cancellationToken);

        if (offlineAlerts.Count == 0) return;

        var now = DateTime.UtcNow;
        foreach (var alert in offlineAlerts)
        {
            alert.IsAcknowledged = true;
            alert.AcknowledgedAt = now;
            alert.AcknowledgedByUserId = "System:AutoResolve";
            if (!alert.Message.Contains("[Tự động đóng"))
            {
                alert.Message += " [Tự động đóng khi thiết bị kết nối lại]";
            }
        }

        await _db.SaveChangesAsync(cancellationToken);

        var recipients = await _db.GetAlertRecipientIdsAsync(telemetry.GardenId, telemetry.ParcelId, "DeviceOffline", cancellationToken);
        await _notificationUpdates.PublishAsync(recipients);
        _logger.LogInformation("Auto-resolved {Count} DeviceOffline alerts for device {DeviceId} as it resumed telemetry.", offlineAlerts.Count, telemetry.DeviceId);
    }

    private static bool IsManagedByClimateProfile(string alertType)
        => alertType is "AirTemperatureHigh" or "AirHumidityLow";

    private async Task AutoResolveSafeMetricsAsync(TelemetryDto telemetry, AlertRule[] rules, bool handledByProfile, CancellationToken cancellationToken)
    {
        var safeAlertTypesToResolve = new List<string>();

        var soilLow = rules.First(r => r.Type == "SoilMoistureLow");
        var soilHigh = rules.First(r => r.Type == "SoilMoistureHigh");
        if (!soilLow.IsBreached(soilLow.Value) && !soilHigh.IsBreached(soilHigh.Value))
        {
            safeAlertTypesToResolve.Add("SoilMoistureLow");
            safeAlertTypesToResolve.Add("SoilMoistureHigh");
        }

        var tempLow = rules.First(r => r.Type == "AirTemperatureLow");
        var tempHigh = rules.First(r => r.Type == "AirTemperatureHigh");
        if (!tempLow.IsBreached(tempLow.Value) && !tempHigh.IsBreached(tempHigh.Value))
        {
            safeAlertTypesToResolve.Add("AirTemperatureLow");
            safeAlertTypesToResolve.Add("AirTemperatureHigh");
        }

        var humLow = rules.First(r => r.Type == "AirHumidityLow");
        var humHigh = rules.First(r => r.Type == "AirHumidityHigh");
        if (!humLow.IsBreached(humLow.Value) && !humHigh.IsBreached(humHigh.Value))
        {
            safeAlertTypesToResolve.Add("AirHumidityLow");
            safeAlertTypesToResolve.Add("AirHumidityHigh");
        }

        var lightLow = rules.First(r => r.Type == "LightLow");
        var lightHigh = rules.First(r => r.Type == "LightHigh");
        if (!lightLow.IsBreached(lightLow.Value) && !lightHigh.IsBreached(lightHigh.Value))
        {
            safeAlertTypesToResolve.Add("LightLow");
            safeAlertTypesToResolve.Add("LightHigh");
        }

        var battery = rules.First(r => r.Type == "BatteryLow");
        if (!battery.IsBreached(battery.Value))
        {
            safeAlertTypesToResolve.Add("BatteryLow");
        }

        var rssi = rules.First(r => r.Type == "RssiWeak");
        if (!rssi.IsBreached(rssi.Value))
        {
            safeAlertTypesToResolve.Add("RssiWeak");
        }

        if (handledByProfile)
            safeAlertTypesToResolve.RemoveAll(IsManagedByClimateProfile);
        if (safeAlertTypesToResolve.Count == 0) return;

        var alertsToResolve = await _db.AlertLogs
            .Where(a => a.GardenId == telemetry.GardenId && a.DeviceId == telemetry.DeviceId && a.ParcelId == telemetry.ParcelId
                        && a.ClimateProfileId == null && safeAlertTypesToResolve.Contains(a.AlertType) && !a.IsAcknowledged && !a.IsDeleted)
            .ToListAsync(cancellationToken);

        if (alertsToResolve.Count == 0) return;

        var now = DateTime.UtcNow;
        foreach (var alert in alertsToResolve)
        {
            alert.IsAcknowledged = true;
            alert.AcknowledgedAt = now;
            alert.AcknowledgedByUserId = "System:AutoResolve";
            if (!alert.Message.Contains("[Tự động đóng"))
            {
                alert.Message += " [Tự động đóng khi chỉ số bình thường]";
            }
        }

        await _db.SaveChangesAsync(cancellationToken);

        var recipients = await _db.GetAlertRecipientIdsAsync(telemetry.GardenId, telemetry.ParcelId, "", cancellationToken);
        await _notificationUpdates.PublishAsync(recipients);
        _logger.LogInformation("Auto-resolved {Count} threshold alerts for device {DeviceId} as metrics normalized.", alertsToResolve.Count, telemetry.DeviceId);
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

    private async Task<IReadOnlyList<TelemetryLog>> GetContinuousWindowAsync(
        TelemetryDto telemetry, TimeSpan duration, TimeSpan maxGap, CancellationToken cancellationToken,
        int? climateProfileId = null)
    {
        var end = telemetry.Timestamp;
        var start = end - duration;
        var earliest = start - maxGap;
        var query = _db.TelemetryLogs.AsNoTracking().Where(reading =>
            reading.GardenId == telemetry.GardenId && reading.DeviceId == telemetry.DeviceId && !reading.IsDeleted);

        // Persisted newer data supersedes an out-of-order packet.
        if (await query.AnyAsync(reading => reading.Timestamp > end, cancellationToken)) return [];

        var values = await query.Where(reading => reading.Timestamp >= earliest && reading.Timestamp <= end)
            .OrderBy(reading => reading.Timestamp).ThenBy(reading => reading.Id).ToListAsync(cancellationToken);

        var first = values.FindLastIndex(reading => reading.Timestamp <= start);
        if (first < 0 || values[^1].Timestamp != end) return [];

        // Use the sample at or before the window boundary so the entire interval is covered.
        var windowStart = values[first].Timestamp;
        while (first > 0 && values[first - 1].Timestamp == windowStart)
            first--;

        for (var i = first; i < values.Count; i++)
        {
            if (values[i].DataSource != "Device" ||
                (climateProfileId.HasValue && values[i].ClimateProfileId != climateProfileId.Value) ||
                values[i].ParcelId != telemetry.ParcelId ||
                (i > first && values[i].Timestamp - values[i - 1].Timestamp > maxGap))
                return [];
        }

        return values.GetRange(first, values.Count - first);
    }

    private async Task EvaluateProfileAsync(TelemetryDto telemetry, ParcelClimateProfile profile, CancellationToken ct)
    {
        var sustain = TimeSpan.FromMinutes(profile.SustainMinutes);
        var recovery = TimeSpan.FromMinutes(profile.RecoveryMinutes);
        var gap = TimeSpan.FromSeconds(profile.MaxSampleGapSeconds);
        var longest = sustain > recovery ? sustain : recovery;
        var rules = new[]
        {
            new ClimateRule("AirTemperatureHigh", "Nhiệt độ không khí cao kéo dài", "°C", telemetry.AirTemp,
                profile.HighTemperatureC, profile.CriticalTemperatureC, true, r => r.AirTemperatureMeasured, r => r.AirTemp),
            new ClimateRule("AirHumidityLow", "Độ ẩm không khí thấp kéo dài", "%RH", telemetry.AirHumidity,
                profile.LowHumidityRh, profile.CriticalHumidityRh, false, r => r.AirHumidityMeasured, r => r.AirHumidity)
        };

        // A missing or invalid metric breaks that metric's window, independently of the other sensor.
        var fullWindow = await GetContinuousWindowAsync(telemetry, longest, gap, ct, profile.Id);
        var shorter = longest == sustain ? recovery : sustain;
        IReadOnlyList<TelemetryLog>? shorterWindow = null;
        foreach (var rule in rules)
        {
            var duration = rule.Crosses(rule.Current, rule.Threshold) ? sustain : recovery;
            var window = duration == longest ? fullWindow :
                shorterWindow ??= await GetContinuousWindowAsync(telemetry, shorter, gap, ct, profile.Id);
            if (window.Count == 0 || window.Any(r => !rule.Measured(r) || !double.IsFinite(rule.Read(r)))) continue;

            var open = _db.AlertLogs.Where(a => a.ClimateProfileId == profile.Id && a.DeviceId == telemetry.DeviceId &&
                a.AlertType == rule.Type && a.RecoveredAt == null && !a.IsDeleted);
            if (window.All(r => !rule.Crosses(rule.Read(r), rule.Threshold)))
            {
                var recovered = await open.Where(a => a.TriggeredAt < telemetry.Timestamp)
                    .ExecuteUpdateAsync(a => a.SetProperty(row => row.RecoveredAt, (DateTime?)telemetry.Timestamp), ct);
                if (recovered > 0)
                    await _notificationUpdates.PublishAsync(await _db.GetAlertRecipientIdsAsync(telemetry.GardenId, profile.ParcelId, rule.Type, ct));
                continue;
            }
            if (!window.All(r => rule.Crosses(rule.Read(r), rule.Threshold))) continue;

            var critical = window.All(r => rule.Crosses(rule.Read(r), rule.CriticalThreshold));
            var severity = critical ? "Critical" : "Warning";
            var mode = profile.Approved ? "Đã duyệt" : "Thử nghiệm";
            var message = $"{rule.Description} tại lô #{profile.ParcelId}. Giá trị {rule.Current:F1} {rule.Unit}, " +
                $"ngưỡng {rule.Threshold:F1} {rule.Unit}. Hồ sơ #{profile.Id} ({mode}).";
            var activeAlert = await open.SingleOrDefaultAsync(ct);
            if (activeAlert != null)
            {
                if (critical && activeAlert.Severity != severity)
                {
                    activeAlert.Severity = severity;
                    activeAlert.Message = message;
                    await _db.SaveChangesAsync(ct);
                    await _notificationUpdates.PublishAsync(await _db.GetAlertRecipientIdsAsync(telemetry.GardenId, profile.ParcelId, rule.Type, ct));
                }
                continue;
            }

            var alert = new AlertLog
            {
                GardenId = telemetry.GardenId, ParcelId = profile.ParcelId, ClimateProfileId = profile.Id, DeviceId = telemetry.DeviceId,
                AlertType = rule.Type, Severity = severity, Message = message, TriggeredAt = telemetry.Timestamp
            };
            var recipients = await _db.AddAlertWithNotificationsAsync(alert, ct);
            try
            {
                await _db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
            {
                // A concurrent evaluator already recorded the open episode.
                _db.ChangeTracker.Clear();
                continue;
            }
            await _notificationUpdates.PublishAsync(recipients, alert.Id);
        }
    }

    private sealed record ClimateRule(string Type, string Description, string Unit, double Current, double Threshold,
        double CriticalThreshold, bool High, Func<TelemetryLog, bool> Measured, Func<TelemetryLog, double> Read)
    {
        public bool Crosses(double value, double threshold) => High ? value > threshold : value < threshold;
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

    private async Task CreateIfNotOpenAsync(TelemetryDto telemetry, AlertRule rule, bool isCritical, CancellationToken cancellationToken)
    {
        var existingAlert = await _db.AlertLogs.FirstOrDefaultAsync(alert =>
            alert.GardenId == telemetry.GardenId && alert.DeviceId == telemetry.DeviceId && alert.ParcelId == telemetry.ParcelId
            && alert.ClimateProfileId == null && alert.AlertType == rule.Type && !alert.IsAcknowledged && !alert.IsDeleted, cancellationToken);

        if (existingAlert != null)
        {
            // Chống sinh bản ghi rác: Nếu đã có cảnh báo cùng loại đang mở -> KHÔNG TẠO MỚI.
            // Nếu mức độ nghiêm trọng nâng lên Critical mà bản hiện tại chỉ là Warning: nâng cấp bản ghi hiện tại
            if (isCritical && existingAlert.Severity != "Critical")
            {
                existingAlert.Severity = "Critical";
                existingAlert.Message = $"{rule.Description}: {rule.Value:F1}{rule.Unit}. Ngưỡng cảnh báo: {rule.WarningThreshold:F1}{rule.Unit}; ngưỡng nguy cấp: {rule.CriticalThreshold:F1}{rule.Unit}.";
                existingAlert.TriggeredAt = telemetry.Timestamp;
                await _db.SaveChangesAsync(cancellationToken);

                var recipients = await _db.GetAlertRecipientIdsAsync(telemetry.GardenId, telemetry.ParcelId, rule.Type, cancellationToken);
                await _notificationUpdates.PublishAsync(recipients);
                _logger.LogWarning("Escalated alert {AlertType} to Critical for device {DeviceId} in garden {GardenId}", rule.Type, telemetry.DeviceId, telemetry.GardenId);
            }
            return;
        }

        var severity = isCritical ? "Critical" : "Warning";
        var createdAlert = new AlertLog
        {
            GardenId = telemetry.GardenId,
            ParcelId = telemetry.ParcelId,
            DeviceId = telemetry.DeviceId,
            AlertType = rule.Type,
            Severity = severity,
            Message = $"{rule.Description}: {rule.Value:F1}{rule.Unit}. Ngưỡng cảnh báo: {rule.WarningThreshold:F1}{rule.Unit}; ngưỡng nguy cấp: {rule.CriticalThreshold:F1}{rule.Unit}.",
            TriggeredAt = telemetry.Timestamp,
            CreatedAt = DateTime.UtcNow
        };
        var recipientsNew = await _db.AddAlertWithNotificationsAsync(createdAlert, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        await _notificationUpdates.PublishAsync(recipientsNew, createdAlert.Id);
        _logger.LogWarning("Created {Severity} alert {AlertType} for device {DeviceId} in garden {GardenId}", severity, rule.Type, telemetry.DeviceId, telemetry.GardenId);
    }

    private AlertRule Rule(string type, string description, Metric metric, double value, string unit, double warningThreshold, double criticalThreshold, Func<double, bool> isBreached, Func<double, bool> isCritical)
        => new(type, description, metric, value, unit, warningThreshold, criticalThreshold, isBreached, isCritical);

    private T GetValue<T>(string key, T fallback) where T : struct
        => _configuration.GetValue<T?>(key) ?? fallback;

    private enum Metric { SoilMoisture, AirTemperature, AirHumidity, Light, Battery, Rssi }
    private sealed record AlertRule(string Type, string Description, Metric Metric, double Value, string Unit, double WarningThreshold, double CriticalThreshold, Func<double, bool> IsBreached, Func<double, bool> IsCritical);
}
