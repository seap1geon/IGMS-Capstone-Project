using System.Globalization;
using IGMS.Application.DTOs;
using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using IGMS.Domain.Ginseng;
using IGMS.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IGMS.Infrastructure.Services;

/// <inheritdoc cref="IManagerReportService"/>
/// <remarks>
/// Uses historical climate profile thresholds and confirmed ON commands, with requested duration rather than measured runtime.
/// Aggregation runs in SQL; day buckets follow Vietnam time (UTC+7).
/// </remarks>
public sealed class ManagerReportService(IGMSDbContext db) : IManagerReportService
{
    private const int VietnamOffsetHours = 7;
    private const double ShortRangeDays = 2.5;

    private sealed record Scope(int[] GardenIds, int? ParcelId, string Name, string[] DeviceCodes);

    public async Task<ManagerReportScopeDto> GetScopeAsync(ManagerScopeActor actor, CancellationToken ct)
    {
        var gardens = await VisibleGardens(actor).AsNoTracking()
            .OrderBy(g => g.Name).ThenBy(g => g.Id)
            .Select(g => new { g.Id, g.Name })
            .ToListAsync(ct);
        var gardenIds = gardens.Select(g => g.Id).ToArray();

        var parcels = await db.Parcels.AsNoTracking()
            .Where(p => !p.IsDeleted && gardenIds.Contains(p.GardenId))
            .OrderBy(p => p.Name).ThenBy(p => p.Id)
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.GardenId,
                DeviceCount = db.Devices.Count(d => d.ParcelId == p.Id && !d.IsDeleted)
            })
            .ToListAsync(ct);

        return new ManagerReportScopeDto(gardens
            .Select(g => new ManagerReportGardenOption(g.Id, g.Name, parcels
                .Where(p => p.GardenId == g.Id)
                .Select(p => new ManagerReportParcelOption(p.Id, p.Name, p.DeviceCount))
                .ToList()))
            .ToList());
    }

    public async Task<ManagerReportSummaryDto?> GetSummaryAsync(ManagerScopeActor actor, ManagerReportQuery query, CancellationToken ct)
    {
        query = query.Normalize();
        var scope = await ResolveScopeAsync(actor, query.GardenId, query.ParcelId, ct);
        if (scope == null) return null;

        var (start, end) = (query.FromUtc, query.ToUtc);
        var telemetry = Telemetry(scope, start, end);

        var count = await telemetry.CountAsync(ct);
        double? avgTemp = null, minTemp = null, maxTemp = null;
        double? avgSoil = null, minSoil = null, maxSoil = null;
        double? avgHum = null, avgLight = null, optimalPct = null, quality = null;
        if (count > 0)
        {
            avgTemp = Round(await telemetry.AverageAsync(t => (double)t.AirTemp, ct));
            minTemp = Round(await telemetry.MinAsync(t => (double)t.AirTemp, ct));
            maxTemp = Round(await telemetry.MaxAsync(t => (double)t.AirTemp, ct));
            avgSoil = Round(await telemetry.AverageAsync(t => (double)t.SoilMoisture, ct));
            minSoil = Round(await telemetry.MinAsync(t => (double)t.SoilMoisture, ct));
            maxSoil = Round(await telemetry.MaxAsync(t => (double)t.SoilMoisture, ct));
            avgHum = Round(await telemetry.AverageAsync(t => (double)t.AirHumidity, ct));
            avgLight = Round(await telemetry.AverageAsync(t => (double)t.LightLux, ct));

            var valid = await telemetry.CountAsync(t => t.SoilMoisture >= 0 && t.SoilMoisture <= 100
                && t.AirHumidity >= 0 && t.AirHumidity <= 100 && t.AirTemp >= -40 && t.AirTemp <= 85, ct);
            optimalPct = await db.ClimateComplianceAsync(telemetry, ct);
            quality = Round(valid * 100.0 / count);
        }

        var commands = SuccessfulCommands(scope, start, end);
        var irrigationCount = await commands.CountAsync(ct);
        var autoCount = await commands.CountAsync(c => c.CommandSource == "Automatic", ct);
        var manualCount = await commands.CountAsync(c => c.CommandSource == "Manual", ct);
        var irrigationSeconds = await commands.SumAsync(c => (int?)c.DurationSec, ct) ?? 0;

        var alerts = Alerts(scope).Where(a => a.TriggeredAt >= start && a.TriggeredAt <= end);
        var alertCount = await alerts.CountAsync(ct);
        var acknowledged = await alerts.CountAsync(a => a.IsAcknowledged, ct);
        var critical = await alerts.CountAsync(a => a.Severity == "Critical", ct);

        var parcels = db.Parcels.Where(p => !p.IsDeleted && scope.GardenIds.Contains(p.GardenId));
        var devices = db.Devices.Where(d => !d.IsDeleted && scope.GardenIds.Contains(d.GardenId));
        if (scope.ParcelId is int parcelId)
        {
            parcels = parcels.Where(p => p.Id == parcelId);
            devices = devices.Where(d => d.ParcelId == parcelId);
        }

        return new ManagerReportSummaryDto(
            DateTime.SpecifyKind(start, DateTimeKind.Utc),
            DateTime.SpecifyKind(end, DateTimeKind.Utc),
            scope.Name,
            scope.GardenIds.Length,
            await parcels.CountAsync(ct),
            await devices.CountAsync(ct),
            count,
            optimalPct,
            avgSoil, minSoil, maxSoil,
            avgTemp, minTemp, maxTemp,
            avgHum, avgLight, quality,
            irrigationCount,
            Math.Round(irrigationSeconds / 60.0, 1),
            autoCount,
            manualCount,
            alertCount,
            acknowledged,
            critical);
    }

    public async Task<ManagerReportSeriesDto?> GetSeriesAsync(ManagerScopeActor actor, ManagerReportQuery query, CancellationToken ct)
    {
        query = query.Normalize();
        var scope = await ResolveScopeAsync(actor, query.GardenId, query.ParcelId, ct);
        if (scope == null) return null;

        var (start, end) = (query.FromUtc, query.ToUtc);
        var telemetry = Telemetry(scope, start, end);
        var commandRows = await SuccessfulCommands(scope, start, end)
            .Select(c => new { c.CommandSentAt, c.DurationSec })
            .ToListAsync(ct);

        var hourly = (end - start).TotalDays <= ShortRangeDays;
        var buckets = new Dictionary<DateTime, (double Soil, double Temp, double Hum, double Light, int Samples)>();

        if (hourly)
        {
            var rows = await telemetry
                .GroupBy(t => new { t.Timestamp.Year, t.Timestamp.Month, t.Timestamp.Day, t.Timestamp.Hour })
                .Select(g => new
                {
                    g.Key.Year, g.Key.Month, g.Key.Day, g.Key.Hour,
                    Soil = g.Average(t => (double)t.SoilMoisture),
                    Temp = g.Average(t => (double)t.AirTemp),
                    Hum = g.Average(t => (double)t.AirHumidity),
                    Light = g.Average(t => (double)t.LightLux),
                    Samples = g.Count()
                })
                .ToListAsync(ct);
            foreach (var row in rows)
                buckets[new DateTime(row.Year, row.Month, row.Day, row.Hour, 0, 0, DateTimeKind.Utc)] = (row.Soil, row.Temp, row.Hum, row.Light, row.Samples);
        }
        else
        {
            var rows = await telemetry
                .GroupBy(t => t.Timestamp.AddHours(VietnamOffsetHours).Date)
                .Select(g => new
                {
                    LocalDate = g.Key,
                    Soil = g.Average(t => (double)t.SoilMoisture),
                    Temp = g.Average(t => (double)t.AirTemp),
                    Hum = g.Average(t => (double)t.AirHumidity),
                    Light = g.Average(t => (double)t.LightLux),
                    Samples = g.Count()
                })
                .ToListAsync(ct);
            foreach (var row in rows)
                buckets[DateTime.SpecifyKind(row.LocalDate.AddHours(-VietnamOffsetHours), DateTimeKind.Utc)] = (row.Soil, row.Temp, row.Hum, row.Light, row.Samples);
        }

        // Every bucket of the range is returned (empty ones as null) so the chart shows gaps instead of joining distant points.
        var step = hourly ? TimeSpan.FromHours(1) : TimeSpan.FromDays(1);
        var first = hourly
            ? new DateTime(start.Year, start.Month, start.Day, start.Hour, 0, 0, DateTimeKind.Utc)
            : DateTime.SpecifyKind(start.AddHours(VietnamOffsetHours).Date.AddHours(-VietnamOffsetHours), DateTimeKind.Utc);

        var points = new List<ManagerReportPointDto>();
        for (var bucket = first; bucket <= end; bucket += step)
        {
            var bucketEnd = bucket + step;
            var minutes = commandRows.Where(c => c.CommandSentAt >= bucket && c.CommandSentAt < bucketEnd).Sum(c => c.DurationSec) / 60.0;
            var local = bucket.AddHours(VietnamOffsetHours);
            var label = hourly
                ? local.ToString("HH:00 dd/MM", CultureInfo.InvariantCulture)
                : local.ToString("dd/MM", CultureInfo.InvariantCulture);

            if (buckets.TryGetValue(bucket, out var value))
                points.Add(new ManagerReportPointDto(bucket, label, Round(value.Soil), Round(value.Temp), Round(value.Hum), Round(value.Light), Math.Round(minutes, 1), value.Samples));
            else
                points.Add(new ManagerReportPointDto(bucket, label, null, null, null, null, Math.Round(minutes, 1), 0));
        }

        return new ManagerReportSeriesDto(hourly ? "hour" : "day", points);
    }

    public async Task<ManagerAlertPageDto?> GetParcelAlertsAsync(ManagerScopeActor actor, int parcelId, bool? acknowledged, string? search,
        int page, int pageSize, CancellationToken ct)
    {
        var scope = await ResolveScopeAsync(actor, null, parcelId, ct);
        if (scope == null) return null;

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);

        var all = Alerts(scope).AsNoTracking();
        var allCount = await all.CountAsync(ct);
        var openCount = await all.CountAsync(a => !a.IsAcknowledged, ct);

        var query = all;
        if (acknowledged.HasValue) query = query.Where(a => a.IsAcknowledged == acknowledged.Value);
        var term = search?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            query = query.Where(a => a.Message.Contains(term)
                || (a.DeviceId != null && a.DeviceId.Contains(term))
                || a.AlertType.Contains(term));
        }

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderBy(a => a.IsAcknowledged).ThenByDescending(a => a.TriggeredAt).ThenByDescending(a => a.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync(ct);

        var items = rows.Select(a => new ManagerAlertDto(
            a.Id,
            a.DeviceId,
            a.AlertType,
            a.Message,
            a.Severity,
            a.IsAcknowledged,
            DateTime.SpecifyKind(a.TriggeredAt, DateTimeKind.Utc),
            a.AcknowledgedAt.HasValue ? DateTime.SpecifyKind(a.AcknowledgedAt.Value, DateTimeKind.Utc) : null,
            a.RecoveredAt.HasValue ? DateTime.SpecifyKind(a.RecoveredAt.Value, DateTimeKind.Utc) : null,
            a.ParcelId)).ToList();

        return new ManagerAlertPageDto(items, total, allCount, openCount, allCount - openCount, page, pageSize);
    }

    public async Task<bool> SetParcelAlertAcknowledgedAsync(ManagerScopeActor actor, int parcelId, long alertId, bool acknowledged, CancellationToken ct)
    {
        var scope = await ResolveScopeAsync(actor, null, parcelId, ct);
        if (scope == null) return false;

        var alert = await Alerts(scope).FirstOrDefaultAsync(a => a.Id == alertId, ct);
        if (alert == null) return false;
        if (alert.IsAcknowledged == acknowledged) return true;

        alert.IsAcknowledged = acknowledged;
        alert.AcknowledgedAt = acknowledged ? DateTime.UtcNow : null;
        alert.AcknowledgedByUserId = acknowledged ? actor.UserId : null;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<ManagerMonitoringDto> GetMonitoringOverviewAsync(ManagerScopeActor actor, CancellationToken ct)
    {
        var nowUtc = DateTime.UtcNow;
        var gardens = await VisibleGardens(actor).AsNoTracking()
            .OrderBy(g => g.Name).ThenBy(g => g.Id)
            .Select(g => new { g.Id, g.Name })
            .ToListAsync(ct);
        var gardenIds = gardens.Select(g => g.Id).ToArray();
        var gardenNames = gardens.ToDictionary(g => g.Id, g => g.Name);

        var parcels = await db.Parcels.AsNoTracking()
            .Where(p => !p.IsDeleted && gardenIds.Contains(p.GardenId))
            .Select(p => new { p.Id, p.Name, p.GardenId, p.CultivationStatus })
            .ToListAsync(ct);
        var parcelIds = parcels.Select(p => p.Id).ToArray();

        var devices = await db.Devices.AsNoTracking()
            .Where(d => !d.IsDeleted && gardenIds.Contains(d.GardenId))
            .Select(d => new
            {
                d.Id,
                d.DeviceCode,
                d.DeviceType,
                d.GardenId,
                d.ParcelId,
                d.HardwarePumpStatus,
                d.HardwareSwitchMode,
                d.HardwareStateUpdatedAt,
                RuleEnabled = d.IrrigationRule != null && !d.IrrigationRule.IsDeleted && d.IrrigationRule.IsEnabled,
                RuleDryThreshold = d.IrrigationRule != null && !d.IrrigationRule.IsDeleted ? (double?)d.IrrigationRule.DryThreshold : null,
                RuleWetThreshold = d.IrrigationRule != null && !d.IrrigationRule.IsDeleted ? (double?)d.IrrigationRule.WetThreshold : null
            })
            .ToListAsync(ct);

        // Latest reading and latest irrigation command of each device code (one grouped query each).
        var latestReadings = await db.TelemetryLogs.AsNoTracking()
            .Where(t => !t.IsDeleted && gardenIds.Contains(t.GardenId))
            .GroupBy(t => new { t.GardenId, t.DeviceId })
            .Select(g => g.OrderByDescending(t => t.Timestamp).First())
            .ToListAsync(ct);
        var readings = latestReadings
            .GroupBy(r => (r.GardenId, r.DeviceId))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.Timestamp).First());

        var latestCommands = await db.IrrigationCommandLogs.AsNoTracking()
            .Where(c => !c.IsDeleted && c.RelayId == 1 && gardenIds.Contains(c.GardenId))
            .GroupBy(c => new { c.GardenId, c.DeviceId })
            .Select(g => g.OrderByDescending(c => c.CommandSentAt).First())
            .ToListAsync(ct);
        var commands = latestCommands
            .GroupBy(c => (c.GardenId, c.DeviceId))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.CommandSentAt).First());

        var openAlerts = await db.AlertLogs.AsNoTracking()
            .Where(a => !a.IsDeleted && !a.IsAcknowledged && gardenIds.Contains(a.GardenId))
            .Select(a => new { a.Id, a.GardenId, a.ParcelId, a.DeviceId, a.AlertType, a.Severity, a.TriggeredAt })
            .ToListAsync(ct);
        var alertsByDevice = openAlerts
            .Where(a => a.DeviceId != null)
            .GroupBy(a => (a.GardenId, DeviceId: a.DeviceId!))
            .ToDictionary(g => g.Key, g => g.OrderBy(a => a.Severity == "Critical" ? 0 : 1).ThenByDescending(a => a.TriggeredAt).ToList());

        var diseases = await db.ParcelDiseaseRecords.AsNoTracking()
            .Where(r => !r.IsDeleted && r.Status == DiseaseRecordStatuses.Treating && parcelIds.Contains(r.ParcelId))
            .OrderByDescending(r => r.DetectedOn)
            .Select(r => new { r.ParcelId, r.DiseaseCode })
            .ToListAsync(ct);
        var holds = await db.IrrigationHolds.AsNoTracking()
            .Where(h => h.EndedAt == null && h.ParcelId != null && parcelIds.Contains(h.ParcelId.Value))
            .Select(h => new { ParcelId = h.ParcelId!.Value, h.GuardType, h.Reason })
            .ToListAsync(ct);

        // Climate limits & soil band per parcel: newest in-effect climate profile (approved first), overridden by active parcel/device irrigation rules.
        var profiles = await db.ParcelClimateProfiles.AsNoTracking()
            .Where(p => parcelIds.Contains(p.ParcelId) && p.EffectiveAt <= nowUtc)
            .Select(p => new { p.ParcelId, p.GrowthStage, p.Approved, p.EffectiveAt, p.HighTemperatureC, p.CriticalTemperatureC, p.LowHumidityRh, p.CriticalHumidityRh })
            .ToListAsync(ct);
        var limitsByParcel = profiles
            .GroupBy(p => p.ParcelId)
            .ToDictionary(g => g.Key, g =>
            {
                var p = g.OrderByDescending(x => x.Approved).ThenByDescending(x => x.EffectiveAt).First();
                var d = MonitoringClimateLimits.Default with
                {
                    TemperatureHighWarning = p.HighTemperatureC,
                    TemperatureHighCritical = Math.Max(p.HighTemperatureC, p.CriticalTemperatureC),
                    HumidityLowWarning = p.LowHumidityRh,
                    HumidityLowCritical = Math.Min(p.LowHumidityRh, p.CriticalHumidityRh)
                };
                var stage = FindGrowthStage(p.GrowthStage);
                return stage != null ? MonitoringRules.WithSoilBand(d, stage.DryThreshold, stage.WetThreshold) : d;
            });

        var activeParcelSoilRule = devices
            .Where(d => d.ParcelId != null && d.RuleEnabled && d.RuleDryThreshold is double dry && d.RuleWetThreshold is double wet && wet > dry)
            .GroupBy(d => d.ParcelId!.Value)
            .ToDictionary(g => g.Key, g => g.OrderBy(d => d.Id).First());

        var deviceSoilLow = new Dictionary<int, double>();

        MonitoringDeviceDto BuildDevice(int id, string code, string? type, int gardenId, int? parcelId,
            string? hardwarePumpStatus, string? hardwareSwitchMode, DateTime? hardwareStateUpdatedAt,
            bool ruleEnabled, double? ruleDryThreshold, double? ruleWetThreshold)
        {
            var limits = parcelId is int pid && limitsByParcel.TryGetValue(pid, out var found) ? found : MonitoringClimateLimits.Default;
            if (ruleEnabled && ruleDryThreshold is double devDry && ruleWetThreshold is double devWet && devWet > devDry)
                limits = MonitoringRules.WithSoilBand(limits, devDry, devWet);
            else if (parcelId is int parcelKey && activeParcelSoilRule.TryGetValue(parcelKey, out var parcelRule))
                limits = MonitoringRules.WithSoilBand(limits, parcelRule.RuleDryThreshold!.Value, parcelRule.RuleWetThreshold!.Value);

            deviceSoilLow[id] = limits.SoilOptimalLow;
            readings.TryGetValue((gardenId, code), out var reading);
            DateTime? lastSeen = reading != null ? DateTime.SpecifyKind(reading.Timestamp, DateTimeKind.Utc) : null;
            var online = MonitoringRules.IsOnline(lastSeen, nowUtc);

            // Preserve last recorded readings so offline rows can display muted telemetry, while keeping metric levels NoData when offline.
            var hasReading = reading != null;
            double? soil = hasReading ? Round(reading!.SoilMoisture) : null;
            double? temperature = hasReading && reading!.AirTemperatureMeasured ? Round(reading.AirTemp) : null;
            double? humidity = hasReading && reading!.AirHumidityMeasured ? Round(reading.AirHumidity) : null;
            var soilLevel = online ? MonitoringRules.SoilLevel(soil, limits) : MonitoringLevels.NoData;
            var temperatureLevel = online ? MonitoringRules.TemperatureLevel(temperature, limits) : MonitoringLevels.NoData;
            var humidityLevel = online ? MonitoringRules.HumidityLevel(humidity, limits) : MonitoringLevels.NoData;

            alertsByDevice.TryGetValue((gardenId, code), out var deviceAlerts);
            var openCount = deviceAlerts?.Count ?? 0;
            var criticalCount = deviceAlerts?.Count(a => a.Severity == "Critical") ?? 0;
            var topAlert = deviceAlerts?.FirstOrDefault();
            var (level, issue, issueLevel) = MonitoringRules.EvaluateDevice(lastSeen, online, soilLevel, soil, temperatureLevel, temperature,
                limits, humidityLevel, openCount, criticalCount, topAlert == null ? null : MonitoringRules.AlertTypeLabel(topAlert.AlertType));

            commands.TryGetValue((gardenId, code), out var command);
            var normalizedSwitchMode = MonitoringRules.NormalizeSwitchMode(hardwareSwitchMode);
            var hasValve = MonitoringRules.HasValve(type)
                || MonitoringRules.NormalizeRelayStatus(hardwarePumpStatus) != null
                || command != null;
            var irrigating = false;
            var remaining = 0;
            var pumpStatus = "UNKNOWN";
            if (hasValve)
            {
                var pumpState = OperationalReporting.ResolvePumpState(
                    online, command, hardwarePumpStatus, hardwareStateUpdatedAt, nowUtc);
                irrigating = pumpState.IsIrrigating;
                remaining = pumpState.RemainingSec;
                pumpStatus = pumpState.PumpStatus;
            }

            return new MonitoringDeviceDto(id, code, MonitoringRules.DeviceTypeLabel(type), hasValve, lastSeen, online,
                soil, temperature, humidity, soilLevel, temperatureLevel, humidityLevel,
                openCount, deviceAlerts?.Select(a => a.Id).ToList() ?? [], issue, issueLevel, irrigating, remaining, level,
                pumpStatus, normalizedSwitchMode);
        }

        static IReadOnlyList<MonitoringDeviceDto> Sort(IEnumerable<MonitoringDeviceDto> items) => items
            .OrderBy(d => MonitoringLevels.Rank(d.Level)).ThenBy(d => d.DeviceCode, StringComparer.OrdinalIgnoreCase).ToList();

        var parcelDtos = new List<MonitoringParcelDto>();
        foreach (var parcel in parcels)
        {
            var parcelDevices = Sort(devices.Where(d => d.ParcelId == parcel.Id)
                .Select(d => BuildDevice(d.Id, d.DeviceCode, d.DeviceType, d.GardenId, d.ParcelId,
                    d.HardwarePumpStatus, d.HardwareSwitchMode, d.HardwareStateUpdatedAt,
                    d.RuleEnabled, d.RuleDryThreshold, d.RuleWetThreshold)));
            var parcelDiseases = diseases.Where(r => r.ParcelId == parcel.Id)
                .Select(r => GinsengDiseases.Label(r.DiseaseCode)).Distinct().ToList();
            var parcelHolds = holds.Where(h => h.ParcelId == parcel.Id)
                .Select(h => $"{IrrigationGuardTypes.Label(h.GuardType)}: {h.Reason}").Distinct().ToList();
            var level = MonitoringRules.ParcelLevel(parcelDevices.Select(d => d.Level), parcelDiseases.Count > 0, parcelHolds.Count > 0);
            parcelDtos.Add(new MonitoringParcelDto(parcel.Id, parcel.Name, parcel.GardenId, gardenNames.GetValueOrDefault(parcel.GardenId, ""),
                parcel.CultivationStatus, parcelDiseases, parcelHolds, level, parcelDevices));
        }

        // Devices installed in a garden but not yet assigned to a parcel get one group per garden.
        foreach (var group in devices.Where(d => d.ParcelId == null || !parcelIds.Contains(d.ParcelId.Value)).GroupBy(d => d.GardenId))
        {
            var unassigned = Sort(group.Select(d => BuildDevice(d.Id, d.DeviceCode, d.DeviceType, d.GardenId, null,
                d.HardwarePumpStatus, d.HardwareSwitchMode, d.HardwareStateUpdatedAt,
                d.RuleEnabled, d.RuleDryThreshold, d.RuleWetThreshold)));
            parcelDtos.Add(new MonitoringParcelDto(null, "Chưa gán lô", group.Key, gardenNames.GetValueOrDefault(group.Key, ""),
                "", [], [], MonitoringRules.ParcelLevel(unassigned.Select(d => d.Level), false, false), unassigned));
        }

        parcelDtos = parcelDtos
            .OrderBy(p => MonitoringLevels.Rank(p.Level))
            .ThenBy(p => p.GardenName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(p => p.ParcelId == null ? 1 : 0)
            .ThenBy(p => p.ParcelName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var allDevices = parcelDtos.SelectMany(p => p.Devices).ToList();
        var assignedParcels = parcelDtos.Where(p => p.ParcelId != null).ToList();
        bool AnyMetric(MonitoringParcelDto p, Func<MonitoringDeviceDto, string> metric) =>
            p.Devices.Any(d => metric(d) is MonitoringLevels.Warning or MonitoringLevels.Critical);
        var outOfRange = assignedParcels.Where(p => AnyMetric(p, d => d.SoilLevel) || AnyMetric(p, d => d.TemperatureLevel) || AnyMetric(p, d => d.HumidityLevel)).ToList();

        var totals = new MonitoringTotalsDto(
            gardens.Count,
            parcels.Count,
            allDevices.Count,
            allDevices.Count(d => d.IsOnline),
            allDevices.Count(d => !d.IsOnline),
            allDevices.Count(d => d.IsIrrigating),
            allDevices.Count(d => MonitoringRules.NeedsAttention(d.Level)),
            allDevices.Count(d => !MonitoringRules.NeedsAttention(d.Level)),
            outOfRange.Count,
            outOfRange.Count(p => p.Devices.Any(d => d.SoilLevel == MonitoringLevels.Critical || d.TemperatureLevel == MonitoringLevels.Critical || d.HumidityLevel == MonitoringLevels.Critical)),
            outOfRange.Count(p => p.Devices.Any(d => d.SoilLevel is MonitoringLevels.Warning or MonitoringLevels.Critical && d.SoilMoisture < deviceSoilLow.GetValueOrDefault(d.Id, MonitoringRules.SoilOptimalLow))),
            outOfRange.Count(p => p.Devices.Any(d => d.TemperatureLevel is MonitoringLevels.Warning or MonitoringLevels.Critical)),
            outOfRange.Count(p => p.Devices.Any(d => d.HumidityLevel is MonitoringLevels.Warning or MonitoringLevels.Critical)),
            openAlerts.Count,
            openAlerts.Count(a => a.Severity == "Critical"),
            assignedParcels.Count(p => p.Diseases.Count > 0),
            assignedParcels.Count(p => p.HoldReasons.Count > 0));

        return new ManagerMonitoringDto(nowUtc, gardens.Select(g => new MonitoringGardenDto(g.Id, g.Name)).ToList(), totals, parcelDtos);
    }

    public async Task<MonitoringIncidentPageDto> GetRecentIncidentsAsync(ManagerScopeActor actor, string? filter, int take, CancellationToken ct)
    {
        take = Math.Clamp(take, 1, 50);
        var since = DateTime.UtcNow.AddDays(-30);
        var gardens = await VisibleGardens(actor).AsNoTracking().Select(g => new { g.Id, g.Name }).ToListAsync(ct);
        var gardenIds = gardens.Select(g => g.Id).ToArray();
        var gardenNames = gardens.ToDictionary(g => g.Id, g => g.Name);

        var parcels = await db.Parcels.AsNoTracking()
            .Where(p => !p.IsDeleted && gardenIds.Contains(p.GardenId))
            .Select(p => new { p.Id, p.Name, p.GardenId })
            .ToListAsync(ct);
        var parcelIds = parcels.Select(p => p.Id).ToArray();
        var parcelById = parcels.ToDictionary(p => p.Id);
        // Alerts such as DeviceOffline carry no parcel: resolve it from the device that raised the alert.
        var deviceParcel = (await db.Devices.AsNoTracking()
                .Where(d => !d.IsDeleted && gardenIds.Contains(d.GardenId) && d.ParcelId != null)
                .Select(d => new { d.GardenId, d.DeviceCode, ParcelId = d.ParcelId!.Value })
                .ToListAsync(ct))
            .GroupBy(d => (d.GardenId, d.DeviceCode))
            .ToDictionary(g => g.Key, g => g.First().ParcelId);

        var alerts = db.AlertLogs.AsNoTracking().Where(a => !a.IsDeleted && gardenIds.Contains(a.GardenId));
        var openAlerts = alerts.Where(a => !a.IsAcknowledged);
        var recentAlerts = alerts.Where(a => a.TriggeredAt >= since || !a.IsAcknowledged);
        var diseases = db.ParcelDiseaseRecords.AsNoTracking().Where(r => !r.IsDeleted && parcelIds.Contains(r.ParcelId));
        var treating = diseases.Where(r => r.Status == DiseaseRecordStatuses.Treating);
        var recentDiseases = diseases.Where(r => r.Status == DiseaseRecordStatuses.Treating || r.CreatedAt >= since);

        var openAlertCount = await openAlerts.CountAsync(ct);
        var treatingCount = await treating.CountAsync(ct);
        var allCount = await recentAlerts.CountAsync(ct) + await recentDiseases.CountAsync(ct);

        var mode = filter?.Trim().ToLowerInvariant() switch { "disease" => "disease", "all" => "all", _ => "open" };
        var alertSource = mode switch { "open" => openAlerts, "all" => recentAlerts, _ => alerts.Where(_ => false) };
        var diseaseSource = mode == "all" ? recentDiseases : treating;

        var alertRows = await alertSource.OrderByDescending(a => a.TriggeredAt).ThenByDescending(a => a.Id).Take(take)
            .Select(a => new { a.Id, a.GardenId, a.ParcelId, a.DeviceId, a.AlertType, a.Severity, a.Message, a.IsAcknowledged, a.TriggeredAt, a.AcknowledgedAt })
            .ToListAsync(ct);
        var diseaseRows = await diseaseSource.OrderByDescending(r => r.DetectedOn).ThenByDescending(r => r.Id).Take(take)
            .Select(r => new { r.Id, r.ParcelId, r.DiseaseCode, r.Severity, r.AffectedPlants, r.Measures, r.Status, r.DetectedOn, r.CreatedAt, r.ResolvedAt })
            .ToListAsync(ct);

        var items = new List<MonitoringIncidentDto>();
        foreach (var a in alertRows)
        {
            int? parcelId = a.ParcelId ?? (a.DeviceId != null && deviceParcel.TryGetValue((a.GardenId, a.DeviceId), out var pid) ? pid : null);
            var parcel = parcelId is int id && parcelById.TryGetValue(id, out var p) ? p : null;
            items.Add(new MonitoringIncidentDto("alert", a.Id, a.AlertType, a.AlertType, a.Severity,
                a.Severity switch { "Critical" => "Nguy cấp", "Info" => "Thông tin", _ => "Cảnh báo" },
                a.Message, a.DeviceId, a.GardenId, gardenNames.GetValueOrDefault(a.GardenId, ""), parcel?.Id, parcel?.Name,
                a.IsAcknowledged, DateTime.SpecifyKind(a.TriggeredAt, DateTimeKind.Utc),
                a.AcknowledgedAt.HasValue ? DateTime.SpecifyKind(a.AcknowledgedAt.Value, DateTimeKind.Utc) : null));
        }
        foreach (var r in diseaseRows)
        {
            var parcel = parcelById[r.ParcelId];
            var detail = new List<string>();
            if (r.AffectedPlants is int plants) detail.Add($"Phát hiện trên {plants:N0} cây");
            if (!string.IsNullOrWhiteSpace(r.Measures)) detail.Add($"Biện pháp: {r.Measures.Trim()}");
            // DetectedOn is a Vietnam calendar date; CreatedAt keeps the time it was recorded.
            var occurred = DateTime.SpecifyKind(r.CreatedAt, DateTimeKind.Utc);
            items.Add(new MonitoringIncidentDto("disease", r.Id, r.DiseaseCode, GinsengDiseases.Label(r.DiseaseCode), r.Severity,
                "Mức " + DiseaseSeverities.Label(r.Severity).ToLowerInvariant(),
                detail.Count > 0 ? string.Join(" · ", detail) : $"Phát hiện ngày {r.DetectedOn:dd/MM/yyyy}",
                null, parcel.GardenId, gardenNames.GetValueOrDefault(parcel.GardenId, ""), parcel.Id, parcel.Name,
                r.Status == DiseaseRecordStatuses.Resolved, occurred,
                r.ResolvedAt.HasValue ? DateTime.SpecifyKind(r.ResolvedAt.Value, DateTimeKind.Utc) : null));
        }

        var page = items
            .OrderBy(i => i.IsHandled)
            .ThenByDescending(i => i.OccurredAtUtc)
            .Take(take)
            .ToList();
        var totalForFilter = mode switch { "open" => openAlertCount + treatingCount, "disease" => treatingCount, _ => allCount };
        return new MonitoringIncidentPageDto(page, openAlertCount + treatingCount, treatingCount, allCount, totalForFilter);
    }

    public async Task<bool> SetAlertAcknowledgedAsync(ManagerScopeActor actor, long alertId, bool acknowledged, CancellationToken ct)
    {
        var gardenIds = VisibleGardens(actor).Select(g => g.Id);
        var alert = await db.AlertLogs.FirstOrDefaultAsync(a => a.Id == alertId && !a.IsDeleted && gardenIds.Contains(a.GardenId), ct);
        if (alert == null) return false;
        if (alert.IsAcknowledged == acknowledged) return true;

        alert.IsAcknowledged = acknowledged;
        alert.AcknowledgedAt = acknowledged ? DateTime.UtcNow : null;
        alert.AcknowledgedByUserId = acknowledged ? actor.UserId : null;
        await db.SaveChangesAsync(ct);
        return true;
    }

    private IQueryable<Garden> VisibleGardens(ManagerScopeActor actor) =>
        actor.IsAdmin ? db.Gardens.Where(g => !g.IsDeleted) : db.ManagedGardens(actor.UserId);

    private async Task<Scope?> ResolveScopeAsync(ManagerScopeActor actor, int? gardenId, int? parcelId, CancellationToken ct)
    {
        var gardens = VisibleGardens(actor);

        if (parcelId.HasValue)
        {
            var parcel = await db.Parcels.AsNoTracking()
                .Where(p => p.Id == parcelId.Value && !p.IsDeleted && gardens.Any(g => g.Id == p.GardenId))
                .Select(p => new { p.Id, p.Name, p.GardenId, GardenName = p.Garden.Name })
                .SingleOrDefaultAsync(ct);
            if (parcel == null || (gardenId.HasValue && gardenId.Value != parcel.GardenId)) return null;

            var codes = await db.Devices.AsNoTracking()
                .Where(d => d.ParcelId == parcel.Id && !d.IsDeleted)
                .Select(d => d.DeviceCode)
                .ToArrayAsync(ct);
            return new Scope([parcel.GardenId], parcel.Id, $"{parcel.GardenName} · {parcel.Name}", codes);
        }

        if (gardenId.HasValue)
        {
            var garden = await gardens.AsNoTracking()
                .Where(g => g.Id == gardenId.Value)
                .Select(g => new { g.Id, g.Name })
                .SingleOrDefaultAsync(ct);
            return garden == null ? null : new Scope([garden.Id], null, garden.Name, []);
        }

        var ids = await gardens.Select(g => g.Id).ToArrayAsync(ct);
        return new Scope(ids, null, "Tất cả vườn quản lý", []);
    }

    private IQueryable<TelemetryLog> Telemetry(Scope scope, DateTime start, DateTime end)
    {
        var query = db.TelemetryLogs.AsNoTracking()
            .Where(t => !t.IsDeleted && scope.GardenIds.Contains(t.GardenId) && t.Timestamp >= start && t.Timestamp <= end);
        return scope.ParcelId is int parcelId ? query.Where(t => t.ParcelId == parcelId) : query;
    }

    private IQueryable<IrrigationCommandLog> SuccessfulCommands(Scope scope, DateTime start, DateTime end)
    {
        var query = db.IrrigationCommandLogs.AsNoTracking()
            .Where(c => !c.IsDeleted && scope.GardenIds.Contains(c.GardenId)
                && c.CommandSentAt >= start && c.CommandSentAt <= end).ConfirmedStarts();
        return scope.ParcelId is int parcelId ? query.Where(c => c.ParcelId == parcelId) : query;
    }

    /// <summary>For a parcel: alerts tagged with the parcel, plus alerts raised by its devices (e.g. DeviceOffline has no parcel).</summary>
    private IQueryable<AlertLog> Alerts(Scope scope)
    {
        var query = db.AlertLogs.Where(a => !a.IsDeleted && scope.GardenIds.Contains(a.GardenId));
        if (scope.ParcelId is not int parcelId) return query;
        var codes = scope.DeviceCodes;
        return query.Where(a => a.ParcelId == parcelId || (a.DeviceId != null && codes.Contains(a.DeviceId)));
    }

    private static GinsengStageDefinition? FindGrowthStage(string? stage)
    {
        var key = stage?.Trim();
        if (string.IsNullOrEmpty(key)) return null;
        return GinsengGrowthStages.All.FirstOrDefault(item =>
            string.Equals(item.Code, key, StringComparison.OrdinalIgnoreCase)
            || string.Equals(item.Name, key, StringComparison.OrdinalIgnoreCase));
    }

    private static double Round(double value) => Math.Round(value, 1);
}
