using System.Globalization;
using IGMS.Application.DTOs;
using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using IGMS.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IGMS.Infrastructure.Services;

/// <inheritdoc cref="IManagerReportService"/>
/// <remarks>
/// Uses the same agronomic rules as the farmer report (api/farmer/reports): optimal climate = 15–25 °C and soil moisture 60–75 %,
/// a successful irrigation is a command with status SUCCESS or Acknowledged. Aggregation runs in SQL; day buckets follow Vietnam time (UTC+7).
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

            var optimal = await telemetry.CountAsync(t => t.AirTemp >= 15 && t.AirTemp <= 25 && t.SoilMoisture >= 60 && t.SoilMoisture <= 75, ct);
            var valid = await telemetry.CountAsync(t => t.SoilMoisture >= 0 && t.SoilMoisture <= 100
                && t.AirHumidity >= 0 && t.AirHumidity <= 100 && t.AirTemp >= -40 && t.AirTemp <= 85, ct);
            optimalPct = Round(optimal * 100.0 / count);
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
                && c.CommandSentAt >= start && c.CommandSentAt <= end
                && (c.Status == "SUCCESS" || c.Status == "Acknowledged"));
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

    private static double Round(double value) => Math.Round(value, 1);
}
