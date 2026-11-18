using System.Security.Claims;
using IGMS.Application.DTOs;
using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using IGMS.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IGMS.WebApi.Controllers;

/// <summary>Farmer-facing data and commands, reusable by the web portal and mobile clients.</summary>
[ApiController]
[Route("api/farmer")]
[Authorize(Roles = "Farmer,SystemAdmin")]
public class FarmerController : ControllerBase
{
    private readonly IGMSDbContext _db;
    private readonly IMqttService _mqtt;

    public FarmerController(IGMSDbContext db, IMqttService mqtt) => (_db, _mqtt) = (db, mqtt);

    [HttpGet("context")]
    public async Task<ActionResult<FarmerContextDto>> GetContext(CancellationToken cancellationToken)
    {
        if (await GetGardenIdAsync(cancellationToken) is not int gardenId) return Forbid();

        var garden = await _db.Gardens.AsNoTracking().FirstOrDefaultAsync(g => g.Id == gardenId && !g.IsDeleted, cancellationToken);
        return garden is null ? NotFound() : Ok(new FarmerContextDto(
            User.Identity?.Name ?? "Người dùng", User.IsInRole("SystemAdmin") ? "Quản trị hệ thống" : "Nông hộ",
            garden.Name, garden.Location, garden.ElevationMeters));
    }

    [HttpGet("dashboard")]
    public async Task<ActionResult<FarmerDashboardDto>> GetDashboard(CancellationToken cancellationToken)
    {
        if (await GetGardenIdAsync(cancellationToken) is not int gardenId) return Forbid();

        var garden = await _db.Gardens.AsNoTracking().FirstOrDefaultAsync(g => g.Id == gardenId && !g.IsDeleted, cancellationToken);
        if (garden is null) return NotFound();
        var parcels = await VisibleParcels(gardenId).ToListAsync(cancellationToken);
        var devices = await VisibleDevices(gardenId).ToListAsync(cancellationToken);
        var latest = await VisibleTelemetry(gardenId).GroupBy(t => t.DeviceId)
            .Select(g => g.OrderByDescending(t => t.Timestamp).First()).ToListAsync(cancellationToken);
        var readings = latest.ToDictionary(t => t.DeviceId);
        var command = await VisibleCommands(gardenId).OrderByDescending(c => c.CommandSentAt).FirstOrDefaultAsync(cancellationToken);
        var devCommands = await VisibleCommands(gardenId).GroupBy(c => c.DeviceId).Select(g => g.OrderByDescending(c => c.CommandSentAt).First()).ToListAsync(cancellationToken);
        var latestDevCommands = devCommands.ToDictionary(c => c.DeviceId);
        var nowUtc = DateTime.UtcNow;

        var parcelMap = parcels.ToDictionary(p => p.Id);

        var deviceDtos = devices.Select(d => {
            readings.TryGetValue(d.DeviceCode, out var reading);
            if (EnforceParcelAccess && reading?.ParcelId != d.ParcelId) reading = null;
            var hasCmd = latestDevCommands.TryGetValue(d.DeviceCode, out var dCmd) &&
                (!EnforceParcelAccess || dCmd.ParcelId == d.ParcelId);
            bool isIrrigating = hasCmd && dCmd != null && dCmd.Action == "ON" && dCmd.Status != "FAILED" && dCmd.Status != "COMPLETED" && dCmd.Status != "TIMEOUT" && dCmd.CommandSentAt.AddSeconds(dCmd.DurationSec) > nowUtc;
            int remainingSec = isIrrigating ? Math.Max(0, (int)(dCmd!.CommandSentAt.AddSeconds(dCmd.DurationSec) - nowUtc).TotalSeconds) : 0;
            string? parcelName = d.ParcelId.HasValue && parcelMap.TryGetValue(d.ParcelId.Value, out var p) ? p.Name : null;
            return new FarmerDeviceDto(
                d.Id, d.DeviceCode, d.DeviceType, d.Status,
                reading?.Timestamp != null ? DateTime.SpecifyKind(reading.Timestamp, DateTimeKind.Utc) : null,
                reading?.SoilMoisture, reading?.AirTemp, reading?.AirHumidity,
                isIrrigating, remainingSec, isIrrigating ? "ON" : "OFF",
                reading?.LightLux, reading?.BatteryPct, reading?.RssiDbm,
                d.ParcelId, parcelName
            );
        }).ToList();

        var parcelDtos = parcels.Select(p => {
            var pDevices = deviceDtos.Where(d => d.ParcelId == p.Id).ToList();
            var devCodes = pDevices.Select(d => d.DeviceCode).ToList();
            var onlineDevices = pDevices.Where(d => d.LastReadingAt.HasValue && (nowUtc - d.LastReadingAt.Value).TotalMinutes < 15).ToList();
            var pReadings = pDevices.Where(d => d.SoilMoisture.HasValue).ToList();
            var avgSoil = pReadings.Count > 0 ? (double?)Math.Round(pReadings.Average(d => d.SoilMoisture!.Value), 1) : null;
            var avgTemp = pReadings.Count > 0 && pReadings.Any(d => d.AirTemperature.HasValue) ? (double?)Math.Round(pReadings.Where(d => d.AirTemperature.HasValue).Average(d => d.AirTemperature!.Value), 1) : null;
            bool isIrrigating = pDevices.Any(d => d.IsIrrigating);
            return new FarmerParcelDetailDto(
                p.Id, p.Name, p.AreaSquareMeters, p.PlantCount, p.SoilType, p.Description,
                p.IrrigationThreshold, p.CultivationStatus, devCodes,
                avgSoil, avgTemp, pDevices.Count, onlineDevices.Count, isIrrigating
            );
        }).ToList();

        var avgSoilAll = latest.Count == 0 ? null : (double?)Math.Round(latest.Average(t => t.SoilMoisture), 1);
        var avgTempAll = latest.Count == 0 ? null : (double?)Math.Round(latest.Average(t => t.AirTemp), 1);
        var avgHumAll = latest.Count == 0 ? null : (double?)Math.Round(latest.Average(t => t.AirHumidity), 1);
        var avgLightAll = latest.Count == 0 ? null : (double?)Math.Round(latest.Average(t => t.LightLux), 0);

        return Ok(new FarmerDashboardDto(
            garden.Id, garden.Name, garden.Location,
            avgSoilAll, avgTempAll, avgHumAll,
            command?.Status, command?.Action,
            await VisibleAlerts(gardenId).CountAsync(a => !a.IsAcknowledged, cancellationToken),
            deviceDtos,
            parcelDtos,
            avgLightAll
        ));
    }

    [HttpGet("alerts")]
    public async Task<ActionResult<PagedResult<FarmerAlertDto>>> GetAlerts(bool? acknowledged, int page = 1, int pageSize = 10, CancellationToken cancellationToken = default)
    {
        if (await GetGardenIdAsync(cancellationToken) is not int gardenId) return Forbid();

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);
        var query = VisibleAlerts(gardenId).AsNoTracking();
        if (acknowledged.HasValue) query = query.Where(a => a.IsAcknowledged == acknowledged.Value);
        var total = await query.CountAsync(cancellationToken);
        var rawItems = await query.OrderBy(a => a.IsAcknowledged).ThenByDescending(a => a.TriggeredAt).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        var items = rawItems.Select(a => new FarmerAlertDto(
            a.Id,
            a.DeviceId,
            a.AlertType,
            a.Message,
            a.Severity,
            a.IsAcknowledged,
            DateTime.SpecifyKind(a.TriggeredAt, DateTimeKind.Utc),
            a.AcknowledgedAt.HasValue ? DateTime.SpecifyKind(a.AcknowledgedAt.Value, DateTimeKind.Utc) : null,
            a.AcknowledgedByUserId,
            a.ParcelId,
            a.RecoveredAt.HasValue ? DateTime.SpecifyKind(a.RecoveredAt.Value, DateTimeKind.Utc) : null,
            a.ClimateProfileId
        )).ToList();
        return Ok(new PagedResult<FarmerAlertDto>(items, total, page, pageSize));
    }

    [HttpPost("alerts/{id:long}/acknowledge")]
    public async Task<IActionResult> AcknowledgeAlert(long id, [FromQuery] bool? unresolve = false, CancellationToken cancellationToken = default)
    {
        if (await GetGardenIdAsync(cancellationToken) is not int gardenId) return Forbid();

        var alert = await VisibleAlerts(gardenId).FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (alert is null) return NotFound();
        if (unresolve == true)
        {
            alert.IsAcknowledged = false;
            alert.AcknowledgedAt = null;
            alert.AcknowledgedByUserId = null;
        }
        else
        {
            alert.IsAcknowledged = true;
            alert.AcknowledgedAt = DateTime.UtcNow;
            alert.AcknowledgedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        }
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPost("irrigation")]
    public async Task<IActionResult> CreateIrrigationCommand(FarmerIrrigationRequest request, CancellationToken cancellationToken)
    {
        if (request.RelayId is < 1 or > 16 || request.DurationSec is < 1 or > 2700 || request.Action is not ("ON" or "OFF"))
            return BadRequest(new { message = "Relay, hành động hoặc thời lượng không hợp lệ (1-2700 giây)." });

        if (await GetGardenIdAsync(cancellationToken) is not int gardenId) return Forbid();

        var device = await VisibleDevices(gardenId).FirstOrDefaultAsync(d => d.DeviceCode == request.DeviceId, cancellationToken);
        if (device is null) return NotFound(new { message = "Không tìm thấy thiết bị đang hoạt động trong vườn/lô của bạn." });
        if (!SupportsIrrigation(device.DeviceType)) return BadRequest(new { message = "Thiết bị này không hỗ trợ điều khiển tưới." });

        if (request.Action == "ON")
        {
            var activeCmd = await _db.IrrigationCommandLogs.AsNoTracking()
                .Where(c => c.GardenId == gardenId && c.DeviceId == request.DeviceId && c.RelayId == request.RelayId)
                .OrderByDescending(c => c.CommandSentAt)
                .FirstOrDefaultAsync(cancellationToken);

            if (activeCmd != null && activeCmd.Action == "ON" && activeCmd.Status != "FAILED" && activeCmd.Status != "COMPLETED" && activeCmd.Status != "TIMEOUT" && activeCmd.CommandSentAt.AddSeconds(activeCmd.DurationSec) > DateTime.UtcNow)
            {
                return Conflict(new { message = "Thiết bị đang trong chu kỳ tưới. Vui lòng tắt tưới trước khi gửi lệnh mới." });
            }
        }

        var commandId = $"CMD-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
        var log = new IrrigationCommandLog
        {
            CommandId = commandId,
            GardenId = gardenId,
            ParcelId = device.ParcelId,
            DeviceId = request.DeviceId,
            RelayId = request.RelayId,
            Action = request.Action,
            DurationSec = request.DurationSec,
            Status = "Pending",
            CommandSource = "Manual",
            RequestedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier),
            CommandSentAt = DateTime.UtcNow
        };

        _db.IrrigationCommandLogs.Add(log);
        await _db.SaveChangesAsync(cancellationToken);

        await _mqtt.PublishIrrigationCommandAsync(gardenId, request.DeviceId, new IrrigationCommandDto
        {
            CommandId = commandId,
            RelayId = request.RelayId,
            Action = request.Action,
            DurationSec = request.DurationSec
        }, cancellationToken);

        return Accepted(new { commandId, status = "Pending", message = "Lệnh đã được phát tới thiết bị." });
    }

    [HttpGet("irrigation/{commandId}")]
    public async Task<IActionResult> IrrigationStatus(string commandId, CancellationToken ct)
    {
        if (await GetGardenIdAsync(ct) is not int gardenId) return Forbid();
        var command = await VisibleCommands(gardenId).FirstOrDefaultAsync(c => c.CommandId == commandId, ct);
        if (command is null) return NotFound(new { message = "Không tìm thấy lệnh." });
        return Ok(new { 
            commandId = command.CommandId, 
            status = command.Status, 
            action = command.Action, 
            durationSec = command.DurationSec, 
            commandSentAt = DateTime.SpecifyKind(command.CommandSentAt, DateTimeKind.Utc), 
            executedAt = command.ExecutedAt.HasValue ? DateTime.SpecifyKind(command.ExecutedAt.Value, DateTimeKind.Utc) : (DateTime?)null, 
            failureReason = command.FailureReason 
        });
    }

    [HttpGet("reports/environment")]
    public async Task<ActionResult<IReadOnlyList<EnvironmentReportPoint>>> GetEnvironmentReport(DateTime from, DateTime to, int? parcelId = null, string? deviceId = null, CancellationToken cancellationToken = default)
    {
        if (from == default || to == default || to < from || to - from > TimeSpan.FromDays(92)) return BadRequest(new { message = "Choose a valid range up to 92 days." });
        if (await GetGardenIdAsync(cancellationToken) is not int gardenId) return Forbid();

        var telemetryQuery = VisibleTelemetry(gardenId).Where(t => t.Timestamp >= from && t.Timestamp <= to);
        if (parcelId.HasValue) telemetryQuery = telemetryQuery.Where(t => t.ParcelId == parcelId.Value);
        if (!string.IsNullOrWhiteSpace(deviceId)) telemetryQuery = telemetryQuery.Where(t => t.DeviceId == deviceId);

        var commandsQuery = VisibleCommands(gardenId).Where(c => c.CommandSentAt >= from && c.CommandSentAt <= to && (c.Status == "SUCCESS" || c.Status == "Acknowledged"));
        if (parcelId.HasValue) commandsQuery = commandsQuery.Where(c => c.ParcelId == parcelId.Value);
        if (!string.IsNullOrWhiteSpace(deviceId)) commandsQuery = commandsQuery.Where(c => c.DeviceId == deviceId);

        var isShortRange = (to - from).TotalDays <= 2.5;

        var rawTelemetry = await telemetryQuery
            .Select(t => new { t.Timestamp, t.SoilMoisture, t.AirTemp, t.AirHumidity, t.LightLux })
            .ToListAsync(cancellationToken);
        var rawCommands = await commandsQuery
            .Select(c => new { c.CommandSentAt, c.DurationSec })
            .ToListAsync(cancellationToken);

        if (isShortRange)
        {
            var grouped = rawTelemetry
                .GroupBy(t => new DateTime(t.Timestamp.Year, t.Timestamp.Month, t.Timestamp.Day, t.Timestamp.Hour, 0, 0, DateTimeKind.Utc))
                .OrderBy(g => g.Key)
                .Select(g => {
                    var hourStart = g.Key;
                    var hourEnd = hourStart.AddHours(1);
                    var irrMinutes = rawCommands
                        .Where(c => c.CommandSentAt >= hourStart && c.CommandSentAt < hourEnd)
                        .Sum(c => c.DurationSec) / 60.0;
                    return new EnvironmentReportPoint(
                        g.Key,
                        Math.Round(g.Average(t => (double)t.SoilMoisture), 1),
                        Math.Round(g.Average(t => (double)t.AirTemp), 1),
                        Math.Round(g.Average(t => (double)t.AirHumidity), 1),
                        Math.Round(g.Average(t => (double)t.LightLux), 1),
                        Math.Round(irrMinutes, 1)
                    );
                })
                .ToList();

            return Ok(grouped);
        }
        else
        {
            var grouped = rawTelemetry
                .GroupBy(t => DateTime.SpecifyKind(t.Timestamp.Date, DateTimeKind.Utc))
                .OrderBy(g => g.Key)
                .Select(g => {
                    var dayStart = g.Key;
                    var dayEnd = dayStart.AddDays(1);
                    var irrMinutes = rawCommands
                        .Where(c => c.CommandSentAt >= dayStart && c.CommandSentAt < dayEnd)
                        .Sum(c => c.DurationSec) / 60.0;
                    return new EnvironmentReportPoint(
                        g.Key,
                        Math.Round(g.Average(t => (double)t.SoilMoisture), 1),
                        Math.Round(g.Average(t => (double)t.AirTemp), 1),
                        Math.Round(g.Average(t => (double)t.AirHumidity), 1),
                        Math.Round(g.Average(t => (double)t.LightLux), 1),
                        Math.Round(irrMinutes, 1)
                    );
                })
                .ToList();

            return Ok(grouped);
        }
    }

    [HttpGet("reports/summary")]
    public async Task<ActionResult<FarmerReportSummaryDto>> GetReportSummary(DateTime? from = null, DateTime? to = null, int? parcelId = null, string? deviceId = null, CancellationToken cancellationToken = default)
    {
        if (await GetGardenIdAsync(cancellationToken) is not int gardenId) return Forbid();
        var end = to ?? DateTime.UtcNow;
        var start = from ?? end.Date.AddDays(-29);
        if (start > end) (start, end) = (end, start);

        var telemetry = VisibleTelemetry(gardenId).Where(t => t.Timestamp >= start && t.Timestamp <= end);
        if (parcelId.HasValue) telemetry = telemetry.Where(t => t.ParcelId == parcelId.Value);
        if (!string.IsNullOrWhiteSpace(deviceId)) telemetry = telemetry.Where(t => t.DeviceId == deviceId);

        var count = await telemetry.CountAsync(cancellationToken);
        var validCount = await telemetry.CountAsync(t => t.SoilMoisture >= 0 && t.SoilMoisture <= 100 && t.AirHumidity >= 0 && t.AirHumidity <= 100 && t.AirTemp >= -40 && t.AirTemp <= 85, cancellationToken);
        var alerts = VisibleAlerts(gardenId).AsNoTracking().Where(a => a.TriggeredAt >= start && a.TriggeredAt <= end);
        if (parcelId.HasValue) alerts = alerts.Where(a => a.ParcelId == parcelId.Value);
        if (!string.IsNullOrWhiteSpace(deviceId)) alerts = alerts.Where(a => a.DeviceId == deviceId);

        var commands = VisibleCommands(gardenId).Where(c => c.CommandSentAt >= start && c.CommandSentAt <= end);
        if (parcelId.HasValue) commands = commands.Where(c => c.ParcelId == parcelId.Value);
        if (!string.IsNullOrWhiteSpace(deviceId)) commands = commands.Where(c => c.DeviceId == deviceId);

        double? avgTemp = null, minTemp = null, maxTemp = null;
        double? avgSoil = null, minSoil = null, maxSoil = null;
        double? avgHum = null, avgLight = null;
        double? optimalPct = null;

        if (count > 0)
        {
            avgTemp = Math.Round(await telemetry.AverageAsync(t => (double)t.AirTemp, cancellationToken), 1);
            minTemp = Math.Round(await telemetry.MinAsync(t => (double)t.AirTemp, cancellationToken), 1);
            maxTemp = Math.Round(await telemetry.MaxAsync(t => (double)t.AirTemp, cancellationToken), 1);

            avgSoil = Math.Round(await telemetry.AverageAsync(t => (double)t.SoilMoisture, cancellationToken), 1);
            minSoil = Math.Round(await telemetry.MinAsync(t => (double)t.SoilMoisture, cancellationToken), 1);
            maxSoil = Math.Round(await telemetry.MaxAsync(t => (double)t.SoilMoisture, cancellationToken), 1);

            avgHum = Math.Round(await telemetry.AverageAsync(t => (double)t.AirHumidity, cancellationToken), 1);
            avgLight = Math.Round(await telemetry.AverageAsync(t => (double)t.LightLux, cancellationToken), 1);

            var optimalCount = await telemetry.CountAsync(t => t.AirTemp >= 15 && t.AirTemp <= 25 && t.SoilMoisture >= 60 && t.SoilMoisture <= 75, cancellationToken);
            optimalPct = Math.Round(optimalCount * 100.0 / count, 1);
        }

        var totalIrrigationCount = await commands.CountAsync(c => c.Status == "SUCCESS" || c.Status == "Acknowledged", cancellationToken);
        var autoIrrigationCount = await commands.CountAsync(c => c.CommandSource == "Automatic" && (c.Status == "SUCCESS" || c.Status == "Acknowledged"), cancellationToken);
        var manualIrrigationCount = await commands.CountAsync(c => c.CommandSource == "Manual" && (c.Status == "SUCCESS" || c.Status == "Acknowledged"), cancellationToken);
        var totalIrrigationSec = await commands.Where(c => c.Status == "SUCCESS" || c.Status == "Acknowledged").SumAsync(c => (int?)c.DurationSec, cancellationToken) ?? 0;
        var totalIrrigationMinutes = Math.Round(totalIrrigationSec / 60.0, 1);

        var alertCount = await alerts.CountAsync(cancellationToken);
        var ackAlertCount = await alerts.CountAsync(a => a.IsAcknowledged, cancellationToken);
        var sensorQuality = count == 0 ? null : (double?)Math.Round(validCount * 100d / count, 1);

        // Parcel Comparisons
        var parcels = await VisibleParcels(gardenId).OrderBy(p => p.Name).ToListAsync(cancellationToken);
        var allDevices = await VisibleDevices(gardenId).ToListAsync(cancellationToken);
        var gardenTelemetry = VisibleTelemetry(gardenId).Where(t => t.Timestamp >= start && t.Timestamp <= end);
        var gardenCommands = VisibleCommands(gardenId).Where(c => c.CommandSentAt >= start && c.CommandSentAt <= end && (c.Status == "SUCCESS" || c.Status == "Acknowledged"));
        var gardenAlerts = VisibleAlerts(gardenId).Where(a => a.TriggeredAt >= start && a.TriggeredAt <= end);

        var parcelTelemetryGroup = await gardenTelemetry
            .Where(t => t.ParcelId.HasValue)
            .GroupBy(t => t.ParcelId!.Value)
            .Select(g => new {
                ParcelId = g.Key,
                Count = g.Count(),
                AvgSoil = g.Average(t => (double)t.SoilMoisture),
                AvgTemp = g.Average(t => (double)t.AirTemp)
            })
            .ToListAsync(cancellationToken);

        var parcelCommandsGroup = await gardenCommands
            .Where(c => c.ParcelId.HasValue)
            .GroupBy(c => c.ParcelId!.Value)
            .Select(g => new {
                ParcelId = g.Key,
                Count = g.Count(),
                TotalSec = g.Sum(c => c.DurationSec)
            })
            .ToListAsync(cancellationToken);

        var parcelAlertsGroup = await gardenAlerts
            .Where(a => a.ParcelId.HasValue)
            .GroupBy(a => a.ParcelId!.Value)
            .Select(g => new {
                ParcelId = g.Key,
                Count = g.Count()
            })
            .ToListAsync(cancellationToken);

        var comparisonList = new List<FarmerParcelComparisonDto>();
        double? lowestSoilVal = null;
        int? lowestParcelId = null;

        foreach (var p in parcels)
        {
            var tInfo = parcelTelemetryGroup.FirstOrDefault(x => x.ParcelId == p.Id);
            var cInfo = parcelCommandsGroup.FirstOrDefault(x => x.ParcelId == p.Id);
            var aInfo = parcelAlertsGroup.FirstOrDefault(x => x.ParcelId == p.Id);
            var devCount = allDevices.Count(d => d.ParcelId == p.Id);

            double? pAvgSoil = tInfo != null && tInfo.Count > 0 ? Math.Round(tInfo.AvgSoil, 1) : null;
            double? pAvgTemp = tInfo != null && tInfo.Count > 0 ? Math.Round(tInfo.AvgTemp, 1) : null;
            int pIrrCount = cInfo?.Count ?? 0;
            double pIrrMin = Math.Round((cInfo?.TotalSec ?? 0) / 60.0, 1);
            int pAlerts = aInfo?.Count ?? 0;

            string status;
            if (!pAvgSoil.HasValue) status = "Chưa có dữ liệu";
            else if (pAvgSoil.Value < 60) status = "Độ ẩm thấp";
            else if (pAvgSoil.Value > 75) status = "Độ ẩm cao";
            else if (pAvgTemp.HasValue && pAvgTemp.Value > 25) status = "Nhiệt độ cao";
            else status = "Tối ưu";

            if (pAvgSoil.HasValue && (!lowestSoilVal.HasValue || pAvgSoil.Value < lowestSoilVal.Value))
            {
                lowestSoilVal = pAvgSoil.Value;
                lowestParcelId = p.Id;
            }

            comparisonList.Add(new FarmerParcelComparisonDto(
                p.Id,
                p.Name,
                devCount,
                pAvgSoil,
                pAvgTemp,
                pIrrCount,
                pIrrMin,
                pAlerts,
                status
            ));
        }

        if (lowestParcelId.HasValue)
        {
            for (int i = 0; i < comparisonList.Count; i++)
            {
                if (comparisonList[i].ParcelId == lowestParcelId.Value)
                {
                    comparisonList[i] = comparisonList[i] with { IsLowestSoil = true };
                    break;
                }
            }
        }

        // Recent 5 Irrigations
        var recentCmds = await commands
            .OrderByDescending(c => c.CommandSentAt)
            .Take(5)
            .ToListAsync(cancellationToken);

        var recentList = recentCmds.Select(c => {
            var pName = parcels.FirstOrDefault(p => p.Id == c.ParcelId)?.Name;
            return new FarmerRecentIrrigationDto(
                c.CommandId,
                c.DeviceId,
                pName,
                c.DurationSec,
                c.CommandSource ?? "Manual",
                c.Status,
                DateTime.SpecifyKind(c.CommandSentAt, DateTimeKind.Utc)
            );
        }).ToList();

        // Smart Insights (2-3 concise insights)
        var insights = new List<string>();
        if (count > 0)
        {
            insights.Add($"Vi khí hậu đạt chuẩn sinh trưởng sâm Ngọc Linh {optimalPct}% thời gian (Độ ẩm đất TB {avgSoil}%, nhiệt độ TB {avgTemp}°C).");
        }
        else
        {
            insights.Add("Chưa ghi nhận đủ dữ liệu vi khí hậu trong khoảng thời gian đã chọn.");
        }

        if (totalIrrigationCount > 0)
        {
            insights.Add($"Đã kích hoạt {totalIrrigationCount} chu kỳ tưới ({autoIrrigationCount} tự động, {manualIrrigationCount} thủ công) với tổng thời lượng {totalIrrigationMinutes} phút cấp ẩm.");
        }
        else
        {
            insights.Add("Hệ thống không ghi nhận chu kỳ tưới nào trong khoảng thời gian này.");
        }

        var lowestP = comparisonList.FirstOrDefault(x => x.IsLowestSoil);
        if (lowestP != null && lowestP.AverageSoilMoisture.HasValue)
        {
            insights.Add($"Lô '{lowestP.ParcelName}' đang có độ ẩm đất thấp nhất ({lowestP.AverageSoilMoisture}%), cần chú ý theo dõi độ ẩm tầng rễ.");
        }
        else if (alertCount > 0)
        {
            insights.Add($"Ghi nhận {alertCount} cảnh báo ({ackAlertCount} đã xử lý), cảm biến hoạt động với độ tin cậy {sensorQuality ?? 100}%.");
        }
        else
        {
            insights.Add($"Hệ thống vận hành an toàn và ổn định, độ tin cậy telemetry đạt {sensorQuality ?? 100}%.");
        }

        return Ok(new FarmerReportSummaryDto(
            DateTime.SpecifyKind(start, DateTimeKind.Utc),
            DateTime.SpecifyKind(end, DateTimeKind.Utc),
            count,
            avgTemp,
            avgSoil,
            avgHum,
            sensorQuality,
            alertCount,
            ackAlertCount,
            totalIrrigationCount,
            minTemp,
            maxTemp,
            minSoil,
            maxSoil,
            avgLight,
            optimalPct,
            totalIrrigationCount,
            totalIrrigationMinutes,
            autoIrrigationCount,
            manualIrrigationCount,
            comparisonList,
            recentList,
            insights
        ));
    }

    [HttpGet("journals")]
    public async Task<ActionResult<IReadOnlyList<FarmerJournalDto>>> GetJournals(DateTime? from, DateTime? to, int? parcelId, CancellationToken cancellationToken)
    {
        if (await GetGardenIdAsync(cancellationToken) is not int gardenId) return Forbid();
        var query = VisibleJournals(gardenId).AsNoTracking();
        if (from.HasValue) query = query.Where(j => j.EntryDate >= from); if (to.HasValue) query = query.Where(j => j.EntryDate <= to); if (parcelId.HasValue) query = query.Where(j => j.ParcelId == parcelId);
        return Ok(await query.OrderByDescending(j => j.EntryDate).Take(200).Select(j => new FarmerJournalDto(j.Id, j.ParcelId, DateTime.SpecifyKind(j.EntryDate, DateTimeKind.Utc), j.ActivityType, j.Notes, j.PhotoUrl, j.UserId)).ToListAsync(cancellationToken));
    }

    [HttpPost("journals")]
    public async Task<ActionResult<FarmerJournalDto>> CreateJournal(UpsertFarmerJournalRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.ActivityType) || request.ActivityType.Length > 100) return BadRequest(new { message = "An activity type is required." });
        if (await GetGardenIdAsync(cancellationToken) is not int gardenId) return Forbid();

        var parcelId = request.ParcelId;
        if (EnforceParcelAccess && !parcelId.HasValue)
        {
            var assigned = await VisibleParcels(gardenId).Select(p => p.Id).Take(2).ToListAsync(cancellationToken);
            if (assigned.Count != 1)
                return BadRequest(new { message = assigned.Count == 0 ? "Bạn chưa được phân công lô." : "Vui lòng chọn lô cho nhật ký." });
            parcelId = assigned[0];
        }
        if (parcelId.HasValue && !await VisibleParcels(gardenId).AnyAsync(p => p.Id == parcelId, cancellationToken))
            return BadRequest(new { message = "Lô nằm ngoài phạm vi truy cập của bạn." });
        var entry = new FarmingJournal { GardenId = gardenId, ParcelId = parcelId, UserId = User.FindFirstValue(ClaimTypes.NameIdentifier), EntryDate = request.EntryDate == default ? DateTime.UtcNow : request.EntryDate, ActivityType = request.ActivityType.Trim(), Notes = request.Notes?.Trim(), PhotoUrl = request.PhotoUrl?.Trim(), CreatedAt = DateTime.UtcNow };
        _db.FarmingJournals.Add(entry); await _db.SaveChangesAsync(cancellationToken);
        return Created($"api/farmer/journals/{entry.Id}", new FarmerJournalDto(entry.Id, entry.ParcelId, entry.EntryDate, entry.ActivityType, entry.Notes, entry.PhotoUrl, entry.UserId));
    }

    [HttpPut("journals/{id:long}")]
    public async Task<IActionResult> UpdateJournal(long id, UpsertFarmerJournalRequest request, CancellationToken cancellationToken)
    {
        if (await GetGardenIdAsync(cancellationToken) is not int gardenId) return Forbid();
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var entry = await VisibleJournals(gardenId).FirstOrDefaultAsync(j => j.Id == id && j.UserId == userId, cancellationToken);
        if (entry is null) return NotFound(); if (string.IsNullOrWhiteSpace(request.ActivityType) || request.ActivityType.Length > 100) return BadRequest(new { message = "An activity type is required." });
        var parcelId = EnforceParcelAccess ? request.ParcelId ?? entry.ParcelId : request.ParcelId;
        if (parcelId.HasValue && !await VisibleParcels(gardenId).AnyAsync(p => p.Id == parcelId, cancellationToken))
            return BadRequest(new { message = "Lô nằm ngoài phạm vi truy cập của bạn." });
        entry.ParcelId = parcelId; entry.EntryDate = request.EntryDate == default ? entry.EntryDate : request.EntryDate; entry.ActivityType = request.ActivityType.Trim(); entry.Notes = request.Notes?.Trim(); entry.PhotoUrl = request.PhotoUrl?.Trim(); entry.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken); return NoContent();
    }

    [HttpDelete("journals/{id:long}")]
    public async Task<IActionResult> DeleteJournal(long id, CancellationToken cancellationToken)
    {
        if (await GetGardenIdAsync(cancellationToken) is not int gardenId) return Forbid();
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var entry = await VisibleJournals(gardenId).FirstOrDefaultAsync(j => j.Id == id && j.UserId == userId, cancellationToken);
        if (entry is null) return NotFound(); entry.IsDeleted = true; entry.UpdatedAt = DateTime.UtcNow; await _db.SaveChangesAsync(cancellationToken); return NoContent();
    }

    [HttpGet("parcels")]
    public async Task<ActionResult<IReadOnlyList<FarmerParcelDto>>> GetParcels(CancellationToken cancellationToken)
    {
        if (await GetGardenIdAsync(cancellationToken) is not int gardenId) return Forbid();
        return Ok(await VisibleParcels(gardenId).OrderBy(p => p.Name)
            .Select(p => new FarmerParcelDto(p.Id, p.Name)).ToListAsync(cancellationToken));
    }

    [HttpGet("telemetry/recent")]
    public async Task<IActionResult> GetRecentTelemetry(int count = 10, CancellationToken cancellationToken = default)
    {
        if (await GetGardenIdAsync(cancellationToken) is not int gardenId) return Forbid();
        var rows = await VisibleTelemetry(gardenId).OrderByDescending(t => t.Timestamp)
            .Take(Math.Clamp(count, 1, 100)).ToListAsync(cancellationToken);
        var command = await VisibleCommands(gardenId).OrderByDescending(c => c.CommandSentAt).FirstOrDefaultAsync(cancellationToken);
        return Ok(new
        {
            logs = rows.Select(t => new
            {
                timestamp = DateTime.SpecifyKind(t.Timestamp, DateTimeKind.Utc),
                t.DeviceId, t.ParcelId, t.AirTemp, t.AirHumidity, t.SoilMoisture, t.LightLux, t.BatteryPct, t.RssiDbm
            }),
            defaultPumpStatus = command?.Action == "ON" && command.Status is "SUCCESS" or "Acknowledged" or "Pending" ? "ĐANG TƯỚI" : "TẮT"
        });
    }

    private string? CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier);
    private bool EnforceParcelAccess => _db.ParcelAccessEnabled && !User.IsInRole("SystemAdmin");

    private IQueryable<Parcel> VisibleParcels(int gardenId)
    {
        var parcels = EnforceParcelAccess ? _db.FarmerParcels(CurrentUserId) : _db.Parcels;
        return parcels.Where(p => p.GardenId == gardenId && !p.IsDeleted);
    }

    private IQueryable<Device> VisibleDevices(int gardenId)
    {
        var devices = _db.Devices.AsNoTracking().Where(d => d.GardenId == gardenId && !d.IsDeleted);
        var parcels = VisibleParcels(gardenId);
        return EnforceParcelAccess ? devices.Where(d => parcels.Any(p => p.Id == d.ParcelId)) : devices;
    }

    private IQueryable<TelemetryLog> VisibleTelemetry(int gardenId)
    {
        var telemetry = _db.TelemetryLogs.AsNoTracking().Where(t => t.GardenId == gardenId && !t.IsDeleted);
        var parcels = VisibleParcels(gardenId);
        return EnforceParcelAccess ? telemetry.Where(t => parcels.Any(p => p.Id == t.ParcelId)) : telemetry;
    }

    private IQueryable<IrrigationCommandLog> VisibleCommands(int gardenId)
    {
        var commands = _db.IrrigationCommandLogs.AsNoTracking().Where(c => c.GardenId == gardenId && !c.IsDeleted);
        var parcels = VisibleParcels(gardenId);
        return EnforceParcelAccess ? commands.Where(c => parcels.Any(p => p.Id == c.ParcelId)) : commands;
    }

    private IQueryable<AlertLog> VisibleAlerts(int gardenId)
    {
        var alerts = _db.AlertLogs.Where(a => a.GardenId == gardenId && !a.IsDeleted);
        var parcels = VisibleParcels(gardenId);
        return EnforceParcelAccess ? alerts.Where(a => parcels.Any(p => p.Id == a.ParcelId)) : alerts;
    }

    private IQueryable<FarmingJournal> VisibleJournals(int gardenId)
    {
        var journals = _db.FarmingJournals.Where(j => j.GardenId == gardenId && !j.IsDeleted);
        var userId = CurrentUserId;
        var parcels = VisibleParcels(gardenId);
        return EnforceParcelAccess
            ? journals.Where(j => (j.ParcelId == null && j.UserId == userId) || parcels.Any(p => p.Id == j.ParcelId))
            : journals;
    }

    private async Task<int?> GetGardenIdAsync(CancellationToken ct)
    {
        var userId = CurrentUserId;
        var role = User.IsInRole("SystemAdmin") ? "SystemAdmin" : "Farmer";
        if (userId is null || !await _db.ActiveRoleMembers(role).ContainsAsync(userId, ct)) return null;

        var gardenId = await _db.Users.Where(u => u.Id == userId && _db.Gardens.Any(g => g.Id == u.AssignedGardenId && !g.IsDeleted))
            .Select(u => u.AssignedGardenId).SingleOrDefaultAsync(ct);
        if (gardenId.HasValue || role == "Farmer") return gardenId;
        return await _db.Gardens.Where(g => !g.IsDeleted).OrderBy(g => g.Id).Select(g => (int?)g.Id).FirstOrDefaultAsync(ct);
    }

    private static bool SupportsIrrigation(string? deviceType)
    {
        var type = deviceType?.Trim();
        return !string.IsNullOrEmpty(type) &&
            (type.Contains("actuator", StringComparison.OrdinalIgnoreCase) ||
             type.Contains("irrigation", StringComparison.OrdinalIgnoreCase) ||
             type.Contains("pump", StringComparison.OrdinalIgnoreCase) ||
             type.Contains("watering", StringComparison.OrdinalIgnoreCase) ||
             type.Contains("sensor", StringComparison.OrdinalIgnoreCase) ||
             type.Contains("esp32", StringComparison.OrdinalIgnoreCase));
    }
}

public sealed record FarmerContextDto(string UserName, string UserRole, string GardenName, string? GardenLocation, double? GardenElevation);
public sealed record FarmerDashboardDto(int GardenId, string GardenName, string? Location, double? SoilMoisture, double? AirTemperature, double? AirHumidity, string? LatestCommandStatus, string? LatestCommandAction, int UnacknowledgedAlertCount, IReadOnlyList<FarmerDeviceDto> Devices, IReadOnlyList<FarmerParcelDetailDto>? Parcels = null, double? LightLux = null);
public sealed record FarmerDeviceDto(int Id, string DeviceCode, string? DeviceType, string Status, DateTime? LastReadingAt, double? SoilMoisture, double? AirTemperature, double? AirHumidity, bool IsIrrigating = false, int RemainingDurationSec = 0, string PumpStatus = "OFF", double? LightLux = null, int? BatteryPct = null, int? RssiDbm = null, int? ParcelId = null, string? ParcelName = null);
public sealed record FarmerParcelDetailDto(int Id, string Name, double? AreaSquareMeters, int? PlantCount, string? SoilType, string? Description, double IrrigationThreshold, string CultivationStatus, IReadOnlyList<string> DeviceCodes, double? AvgSoilMoisture = null, double? AvgAirTemp = null, int TotalDevices = 0, int OnlineDevices = 0, bool IsIrrigating = false);
public sealed record FarmerAlertDto(long Id, string? DeviceId, string AlertType, string Message, string Severity, bool IsAcknowledged, DateTime TriggeredAt, DateTime? AcknowledgedAt, string? AcknowledgedByUserId = null, int? ParcelId = null, DateTime? RecoveredAt = null, int? ClimateProfileId = null);
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize);
public sealed record FarmerIrrigationRequest(string DeviceId, int RelayId, string Action, int DurationSec);
public sealed record EnvironmentReportPoint(DateTime Date, double SoilMoisture, double AirTemperature, double AirHumidity, double LightLux, double IrrigationMinutes = 0);
public sealed record FarmerParcelComparisonDto(int ParcelId, string ParcelName, int DeviceCount, double? AverageSoilMoisture, double? AverageAirTemperature, int IrrigationCount, double IrrigationMinutes, int AlertCount, string Status, bool IsLowestSoil = false);
public sealed record FarmerRecentIrrigationDto(string CommandId, string DeviceId, string? ParcelName, int DurationSec, string CommandSource, string Status, DateTime CommandSentAt);
public sealed record FarmerReportSummaryDto(DateTime PeriodStartUtc, DateTime PeriodEndUtc, int TelemetryCount, double? AverageAirTemperature, double? AverageSoilMoisture, double? AverageAirHumidity, double? SensorDataQuality, int AlertCount, int AcknowledgedAlertCount, int SuccessfulCommandCount, double? MinAirTemperature = null, double? MaxAirTemperature = null, double? MinSoilMoisture = null, double? MaxSoilMoisture = null, double? AverageLightLux = null, double? OptimalClimatePercentage = null, int TotalIrrigationCount = 0, double TotalIrrigationMinutes = 0, int AutoIrrigationCount = 0, int ManualIrrigationCount = 0, IReadOnlyList<FarmerParcelComparisonDto>? ParcelComparisons = null, IReadOnlyList<FarmerRecentIrrigationDto>? RecentIrrigations = null, IReadOnlyList<string>? SmartInsights = null);
public sealed record FarmerParcelDto(int Id, string Name);
public sealed record FarmerJournalDto(long Id, int? ParcelId, DateTime EntryDate, string ActivityType, string? Notes, string? PhotoUrl, string? UserId);
public sealed record UpsertFarmerJournalRequest(int? ParcelId, DateTime EntryDate, string ActivityType, string? Notes, string? PhotoUrl);
