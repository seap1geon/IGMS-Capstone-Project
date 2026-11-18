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
        return Ok(new { commandId = command.CommandId, status = command.Status, action = command.Action, durationSec = command.DurationSec, commandSentAt = command.CommandSentAt, executedAt = command.ExecutedAt, failureReason = command.FailureReason });
    }

    [HttpGet("reports/environment")]
    public async Task<ActionResult<IReadOnlyList<EnvironmentReportPoint>>> GetEnvironmentReport(DateTime from, DateTime to, CancellationToken cancellationToken)
    {
        if (from == default || to == default || to < from || to - from > TimeSpan.FromDays(92)) return BadRequest(new { message = "Choose a valid range up to 92 days." });
        if (await GetGardenIdAsync(cancellationToken) is not int gardenId) return Forbid();

        var points = await VisibleTelemetry(gardenId).Where(t => t.Timestamp >= from && t.Timestamp <= to).GroupBy(t => t.Timestamp.Date).OrderBy(g => g.Key)
            .Select(g => new EnvironmentReportPoint(g.Key, g.Average(t => (double)t.SoilMoisture), g.Average(t => (double)t.AirTemp), g.Average(t => (double)t.AirHumidity), g.Average(t => (double)t.LightLux))).ToListAsync(cancellationToken);
        return Ok(points);
    }

    [HttpGet("reports/summary")]
    public async Task<ActionResult<FarmerReportSummaryDto>> GetReportSummary(CancellationToken cancellationToken)
    {
        if (await GetGardenIdAsync(cancellationToken) is not int gardenId) return Forbid();
        var end = DateTime.UtcNow; var start = end.Date.AddDays(-29);
        var telemetry = VisibleTelemetry(gardenId).Where(t => t.Timestamp >= start && t.Timestamp <= end);
        var count = await telemetry.CountAsync(cancellationToken);
        var validCount = await telemetry.CountAsync(t => t.SoilMoisture >= 0 && t.SoilMoisture <= 100 && t.AirHumidity >= 0 && t.AirHumidity <= 100 && t.AirTemp >= -40 && t.AirTemp <= 85, cancellationToken);
        var alerts = VisibleAlerts(gardenId).AsNoTracking().Where(a => a.TriggeredAt >= start && a.TriggeredAt <= end);
        var commands = VisibleCommands(gardenId).Where(c => c.CommandSentAt >= start && c.CommandSentAt <= end);
        return Ok(new FarmerReportSummaryDto(start, end, count, count == 0 ? null : Math.Round(await telemetry.AverageAsync(t => (double)t.AirTemp, cancellationToken), 1), count == 0 ? null : Math.Round(await telemetry.AverageAsync(t => (double)t.SoilMoisture, cancellationToken), 1), count == 0 ? null : Math.Round(await telemetry.AverageAsync(t => (double)t.AirHumidity, cancellationToken), 1), count == 0 ? null : Math.Round(validCount * 100d / count, 1), await alerts.CountAsync(cancellationToken), await alerts.CountAsync(a => a.IsAcknowledged, cancellationToken), await commands.CountAsync(c => c.Status == "SUCCESS" || c.Status == "Acknowledged", cancellationToken)));
    }

    [HttpGet("journals")]
    public async Task<ActionResult<IReadOnlyList<FarmerJournalDto>>> GetJournals(DateTime? from, DateTime? to, int? parcelId, CancellationToken cancellationToken)
    {
        if (await GetGardenIdAsync(cancellationToken) is not int gardenId) return Forbid();
        var query = VisibleJournals(gardenId).AsNoTracking();
        if (from.HasValue) query = query.Where(j => j.EntryDate >= from); if (to.HasValue) query = query.Where(j => j.EntryDate <= to); if (parcelId.HasValue) query = query.Where(j => j.ParcelId == parcelId);
        return Ok(await query.OrderByDescending(j => j.EntryDate).Take(200).Select(j => new FarmerJournalDto(j.Id, j.ParcelId, j.EntryDate, j.ActivityType, j.Notes, j.PhotoUrl, j.UserId)).ToListAsync(cancellationToken));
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
public sealed record EnvironmentReportPoint(DateTime Date, double SoilMoisture, double AirTemperature, double AirHumidity, double LightLux);
public sealed record FarmerReportSummaryDto(DateTime PeriodStartUtc, DateTime PeriodEndUtc, int TelemetryCount, double? AverageAirTemperature, double? AverageSoilMoisture, double? AverageAirHumidity, double? SensorDataQuality, int AlertCount, int AcknowledgedAlertCount, int SuccessfulCommandCount);
public sealed record FarmerParcelDto(int Id, string Name);
public sealed record FarmerJournalDto(long Id, int? ParcelId, DateTime EntryDate, string ActivityType, string? Notes, string? PhotoUrl, string? UserId);
public sealed record UpsertFarmerJournalRequest(int? ParcelId, DateTime EntryDate, string ActivityType, string? Notes, string? PhotoUrl);
