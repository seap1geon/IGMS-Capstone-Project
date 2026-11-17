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
        var gardenId = await GetGardenIdAsync(cancellationToken);
        var garden = await _db.Gardens.AsNoTracking().FirstOrDefaultAsync(g => g.Id == gardenId && !g.IsDeleted, cancellationToken);
        return garden is null ? NotFound() : Ok(new FarmerContextDto(
            User.Identity?.Name ?? "Người dùng", User.IsInRole("SystemAdmin") ? "Quản trị hệ thống" : "Nông hộ",
            garden.Name, garden.Location, garden.ElevationMeters));
    }

    [HttpGet("dashboard")]
    public async Task<ActionResult<FarmerDashboardDto>> GetDashboard(CancellationToken cancellationToken)
    {
        var gardenId = await GetGardenIdAsync(cancellationToken);
        var garden = await _db.Gardens.AsNoTracking().FirstOrDefaultAsync(g => g.Id == gardenId && !g.IsDeleted, cancellationToken);
        if (garden is null) return NotFound();
        var devices = await _db.Devices.AsNoTracking().Where(d => d.GardenId == gardenId && !d.IsDeleted).ToListAsync(cancellationToken);
        var latest = await _db.TelemetryLogs.AsNoTracking().Where(t => t.GardenId == gardenId).GroupBy(t => t.DeviceId)
            .Select(g => g.OrderByDescending(t => t.Timestamp).First()).ToListAsync(cancellationToken);
        var readings = latest.ToDictionary(t => t.DeviceId);
        var command = await _db.IrrigationCommandLogs.AsNoTracking().Where(c => c.GardenId == gardenId).OrderByDescending(c => c.CommandSentAt).FirstOrDefaultAsync(cancellationToken);
        var devCommands = await _db.IrrigationCommandLogs.AsNoTracking().Where(c => c.GardenId == gardenId).GroupBy(c => c.DeviceId).Select(g => g.OrderByDescending(c => c.CommandSentAt).First()).ToListAsync(cancellationToken);
        var latestDevCommands = devCommands.ToDictionary(c => c.DeviceId);
        var nowUtc = DateTime.UtcNow;
        return Ok(new FarmerDashboardDto(garden.Id, garden.Name, garden.Location,
            latest.Count == 0 ? null : latest.Average(t => t.SoilMoisture), latest.Count == 0 ? null : latest.Average(t => t.AirTemp), latest.Count == 0 ? null : latest.Average(t => t.AirHumidity),
            command?.Status, command?.Action, await _db.AlertLogs.CountAsync(a => a.GardenId == gardenId && !a.IsAcknowledged, cancellationToken),
            devices.Select(d => {
                readings.TryGetValue(d.DeviceCode, out var reading);
                var hasCmd = latestDevCommands.TryGetValue(d.DeviceCode, out var dCmd);
                bool isIrrigating = hasCmd && dCmd != null && dCmd.Action == "ON" && dCmd.Status != "FAILED" && dCmd.Status != "COMPLETED" && dCmd.Status != "TIMEOUT" && dCmd.CommandSentAt.AddSeconds(dCmd.DurationSec) > nowUtc;
                int remainingSec = isIrrigating ? Math.Max(0, (int)(dCmd!.CommandSentAt.AddSeconds(dCmd.DurationSec) - nowUtc).TotalSeconds) : 0;
                return new FarmerDeviceDto(d.Id, d.DeviceCode, d.DeviceType, d.Status, reading?.Timestamp != null ? DateTime.SpecifyKind(reading.Timestamp, DateTimeKind.Utc) : null, reading?.SoilMoisture, reading?.AirTemp, reading?.AirHumidity, isIrrigating, remainingSec, isIrrigating ? "ON" : "OFF", reading?.LightLux, reading?.BatteryPct, reading?.RssiDbm);
            }).ToList()));
    }

    [HttpGet("alerts")]
    public async Task<ActionResult<PagedResult<FarmerAlertDto>>> GetAlerts(bool? acknowledged, int page = 1, int pageSize = 10, CancellationToken cancellationToken = default)
    {
        var gardenId = await GetGardenIdAsync(cancellationToken);
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);
        var query = _db.AlertLogs.AsNoTracking().Where(a => a.GardenId == gardenId && !a.IsDeleted);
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
            a.AcknowledgedByUserId
        )).ToList();
        return Ok(new PagedResult<FarmerAlertDto>(items, total, page, pageSize));
    }

    [HttpPost("alerts/{id:long}/acknowledge")]
    public async Task<IActionResult> AcknowledgeAlert(long id, [FromQuery] bool? unresolve = false, CancellationToken cancellationToken = default)
    {
        var gardenId = await GetGardenIdAsync(cancellationToken);
        var alert = await _db.AlertLogs.FirstOrDefaultAsync(a => a.Id == id && a.GardenId == gardenId && !a.IsDeleted, cancellationToken);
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
    public async Task<ActionResult<IrrigationCommandResponse>> CreateIrrigationCommand(FarmerIrrigationRequest request, CancellationToken cancellationToken)
    {
        if (request.RelayId is < 1 or > 16 || request.DurationSec is < 1 or > 2700 || request.Action is not ("ON" or "OFF")) return BadRequest(new { message = "Invalid relay, action, or duration." });
        var gardenId = await GetGardenIdAsync(cancellationToken);
        var device = await _db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.DeviceCode == request.DeviceId && d.GardenId == gardenId && !d.IsDeleted && d.Status == "Active", cancellationToken);
        if (device is null) return NotFound(new { message = "Active device not found in your garden." });
        if (!SupportsIrrigation(device.DeviceType)) return BadRequest(new { message = "Irrigation commands are only available for actuator devices." });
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
        _db.IrrigationCommandLogs.Add(new IrrigationCommandLog { CommandId = commandId, GardenId = gardenId, DeviceId = request.DeviceId, RelayId = request.RelayId, Action = request.Action, DurationSec = request.DurationSec, Status = "Pending", CommandSource = "Manual", RequestedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier), CommandSentAt = DateTime.UtcNow });
        await _db.SaveChangesAsync(cancellationToken);
        await _mqtt.PublishIrrigationCommandAsync(gardenId, request.DeviceId, new IrrigationCommandDto { CommandId = commandId, RelayId = request.RelayId, Action = request.Action, DurationSec = request.DurationSec }, cancellationToken);
        return Accepted($"api/farmer/irrigation/{commandId}", new IrrigationCommandResponse(commandId, "Pending"));
    }

    [HttpGet("reports/environment")]
    public async Task<ActionResult<IReadOnlyList<EnvironmentReportPoint>>> GetEnvironmentReport(DateTime from, DateTime to, CancellationToken cancellationToken)
    {
        if (from == default || to == default || to < from || to - from > TimeSpan.FromDays(92)) return BadRequest(new { message = "Choose a valid range up to 92 days." });
        var gardenId = await GetGardenIdAsync(cancellationToken);
        var points = await _db.TelemetryLogs.AsNoTracking().Where(t => t.GardenId == gardenId && t.Timestamp >= from && t.Timestamp <= to).GroupBy(t => t.Timestamp.Date).OrderBy(g => g.Key)
            .Select(g => new EnvironmentReportPoint(g.Key, g.Average(t => (double)t.SoilMoisture), g.Average(t => (double)t.AirTemp), g.Average(t => (double)t.AirHumidity), g.Average(t => (double)t.LightLux))).ToListAsync(cancellationToken);
        return Ok(points);
    }

    [HttpGet("reports/summary")]
    public async Task<ActionResult<FarmerReportSummaryDto>> GetReportSummary(CancellationToken cancellationToken)
    {
        var gardenId = await GetGardenIdAsync(cancellationToken); var end = DateTime.UtcNow; var start = end.Date.AddDays(-29);
        var telemetry = _db.TelemetryLogs.AsNoTracking().Where(t => t.GardenId == gardenId && t.Timestamp >= start && t.Timestamp <= end);
        var count = await telemetry.CountAsync(cancellationToken);
        var validCount = await telemetry.CountAsync(t => t.SoilMoisture >= 0 && t.SoilMoisture <= 100 && t.AirHumidity >= 0 && t.AirHumidity <= 100 && t.AirTemp >= -40 && t.AirTemp <= 85, cancellationToken);
        var alerts = _db.AlertLogs.AsNoTracking().Where(a => !a.IsDeleted && a.GardenId == gardenId && a.TriggeredAt >= start && a.TriggeredAt <= end);
        var commands = _db.IrrigationCommandLogs.AsNoTracking().Where(c => !c.IsDeleted && c.GardenId == gardenId && c.CommandSentAt >= start && c.CommandSentAt <= end);
        return Ok(new FarmerReportSummaryDto(start, end, count, count == 0 ? null : Math.Round(await telemetry.AverageAsync(t => (double)t.AirTemp, cancellationToken), 1), count == 0 ? null : Math.Round(await telemetry.AverageAsync(t => (double)t.SoilMoisture, cancellationToken), 1), count == 0 ? null : Math.Round(await telemetry.AverageAsync(t => (double)t.AirHumidity, cancellationToken), 1), count == 0 ? null : Math.Round(validCount * 100d / count, 1), await alerts.CountAsync(cancellationToken), await alerts.CountAsync(a => a.IsAcknowledged, cancellationToken), await commands.CountAsync(c => c.Status == "SUCCESS", cancellationToken)));
    }

    [HttpGet("journals")]
    public async Task<ActionResult<IReadOnlyList<FarmerJournalDto>>> GetJournals(DateTime? from, DateTime? to, int? parcelId, CancellationToken cancellationToken)
    {
        var gardenId = await GetGardenIdAsync(cancellationToken); var query = _db.FarmingJournals.AsNoTracking().Where(j => j.GardenId == gardenId && !j.IsDeleted);
        if (from.HasValue) query = query.Where(j => j.EntryDate >= from); if (to.HasValue) query = query.Where(j => j.EntryDate <= to); if (parcelId.HasValue) query = query.Where(j => j.ParcelId == parcelId);
        return Ok(await query.OrderByDescending(j => j.EntryDate).Take(200).Select(j => new FarmerJournalDto(j.Id, j.ParcelId, j.EntryDate, j.ActivityType, j.Notes, j.PhotoUrl, j.UserId)).ToListAsync(cancellationToken));
    }

    [HttpPost("journals")]
    public async Task<ActionResult<FarmerJournalDto>> CreateJournal(UpsertFarmerJournalRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.ActivityType) || request.ActivityType.Length > 100) return BadRequest(new { message = "An activity type is required." });
        var gardenId = await GetGardenIdAsync(cancellationToken);
        if (request.ParcelId.HasValue && !await _db.Parcels.AnyAsync(p => p.Id == request.ParcelId && p.GardenId == gardenId && !p.IsDeleted, cancellationToken)) return BadRequest(new { message = "The parcel is not in your garden." });
        var entry = new FarmingJournal { GardenId = gardenId, ParcelId = request.ParcelId, UserId = User.FindFirstValue(ClaimTypes.NameIdentifier), EntryDate = request.EntryDate == default ? DateTime.UtcNow : request.EntryDate, ActivityType = request.ActivityType.Trim(), Notes = request.Notes?.Trim(), PhotoUrl = request.PhotoUrl?.Trim(), CreatedAt = DateTime.UtcNow };
        _db.FarmingJournals.Add(entry); await _db.SaveChangesAsync(cancellationToken);
        return Created($"api/farmer/journals/{entry.Id}", new FarmerJournalDto(entry.Id, entry.ParcelId, entry.EntryDate, entry.ActivityType, entry.Notes, entry.PhotoUrl, entry.UserId));
    }

    [HttpPut("journals/{id:long}")]
    public async Task<IActionResult> UpdateJournal(long id, UpsertFarmerJournalRequest request, CancellationToken cancellationToken)
    {
        var gardenId = await GetGardenIdAsync(cancellationToken); var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var entry = await _db.FarmingJournals.FirstOrDefaultAsync(j => j.Id == id && j.GardenId == gardenId && j.UserId == userId && !j.IsDeleted, cancellationToken);
        if (entry is null) return NotFound(); if (string.IsNullOrWhiteSpace(request.ActivityType) || request.ActivityType.Length > 100) return BadRequest(new { message = "An activity type is required." });
        if (request.ParcelId.HasValue && !await _db.Parcels.AnyAsync(p => p.Id == request.ParcelId && p.GardenId == gardenId && !p.IsDeleted, cancellationToken)) return BadRequest(new { message = "The parcel is not in your garden." });
        entry.ParcelId = request.ParcelId; entry.EntryDate = request.EntryDate == default ? entry.EntryDate : request.EntryDate; entry.ActivityType = request.ActivityType.Trim(); entry.Notes = request.Notes?.Trim(); entry.PhotoUrl = request.PhotoUrl?.Trim(); entry.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken); return NoContent();
    }

    [HttpDelete("journals/{id:long}")]
    public async Task<IActionResult> DeleteJournal(long id, CancellationToken cancellationToken)
    {
        var gardenId = await GetGardenIdAsync(cancellationToken); var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var entry = await _db.FarmingJournals.FirstOrDefaultAsync(j => j.Id == id && j.GardenId == gardenId && j.UserId == userId && !j.IsDeleted, cancellationToken);
        if (entry is null) return NotFound(); entry.IsDeleted = true; entry.UpdatedAt = DateTime.UtcNow; await _db.SaveChangesAsync(cancellationToken); return NoContent();
    }

    private async Task<int> GetGardenIdAsync(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new UnauthorizedAccessException();
        var gardenId = await _db.Users.Where(u => u.Id == userId && u.IsActive).Select(u => u.AssignedGardenId).SingleOrDefaultAsync(cancellationToken);
        if (gardenId.HasValue) return gardenId.Value;
        if (User.IsInRole("SystemAdmin"))
        {
            var fallback = await _db.Gardens.Where(g => !g.IsDeleted).OrderBy(g => g.Id).Select(g => (int?)g.Id).FirstOrDefaultAsync(cancellationToken);
            if (fallback.HasValue) return fallback.Value;
        }
        throw new InvalidOperationException("The farmer is not assigned to a garden.");
    }

    private static bool SupportsIrrigation(string? deviceType)
    {
        var type = deviceType?.Trim();
        return !string.IsNullOrEmpty(type) &&
            (type.Contains("actuator", StringComparison.OrdinalIgnoreCase) ||
             type.Contains("irrigation", StringComparison.OrdinalIgnoreCase) ||
             type.Contains("pump", StringComparison.OrdinalIgnoreCase) ||
             type.Contains("watering", StringComparison.OrdinalIgnoreCase));
    }
}

public sealed record FarmerContextDto(string UserName, string UserRole, string GardenName, string? GardenLocation, double? GardenElevation);
public sealed record FarmerDashboardDto(int GardenId, string GardenName, string? Location, double? SoilMoisture, double? AirTemperature, double? AirHumidity, string? LatestCommandStatus, string? LatestCommandAction, int UnacknowledgedAlertCount, IReadOnlyList<FarmerDeviceDto> Devices);
public sealed record FarmerDeviceDto(int Id, string DeviceCode, string? DeviceType, string Status, DateTime? LastReadingAt, double? SoilMoisture, double? AirTemperature, double? AirHumidity, bool IsIrrigating = false, int RemainingDurationSec = 0, string PumpStatus = "OFF", double? LightLux = null, int? BatteryPct = null, int? RssiDbm = null);
public sealed record FarmerAlertDto(long Id, string? DeviceId, string AlertType, string Message, string Severity, bool IsAcknowledged, DateTime TriggeredAt, DateTime? AcknowledgedAt, string? AcknowledgedByUserId = null);
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize);
public sealed record FarmerIrrigationRequest(string DeviceId, int RelayId, string Action, int DurationSec);
public sealed record IrrigationCommandResponse(string CommandId, string Status);
public sealed record EnvironmentReportPoint(DateTime Date, double SoilMoisture, double AirTemperature, double AirHumidity, double LightLux);
public sealed record FarmerReportSummaryDto(DateTime PeriodStartUtc, DateTime PeriodEndUtc, int TelemetryCount, double? AverageAirTemperature, double? AverageSoilMoisture, double? AverageAirHumidity, double? SensorDataQuality, int AlertCount, int AcknowledgedAlertCount, int SuccessfulCommandCount);
public sealed record FarmerJournalDto(long Id, int? ParcelId, DateTime EntryDate, string ActivityType, string? Notes, string? PhotoUrl, string? UserId);
public sealed record UpsertFarmerJournalRequest(int? ParcelId, DateTime EntryDate, string ActivityType, string? Notes, string? PhotoUrl);
