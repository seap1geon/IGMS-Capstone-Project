using System.Security.Claims;
using IGMS.Application.DTOs;
using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using IGMS.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IGMS.WebAdmin.Controllers;

[Route("Farmer/[action]")]
[Authorize(Roles = "Farmer,SystemAdmin")]
public class FarmerController : Controller
{
    private readonly IGMSDbContext _db;
    private readonly IMqttService _mqtt;

    public FarmerController(IGMSDbContext db, IMqttService mqtt)
    {
        _db = db;
        _mqtt = mqtt;
    }
    [HttpGet]
    [Route("~/Farmer")]
    [Route("~/Farmer/Index")]
    public IActionResult Index()
    {
        SetPageContext();
        return View();
    }

    [HttpGet]
    public IActionResult Devices()
    {
        SetPageContext();
        return View();
    }

    [HttpGet]
    public IActionResult Alerts()
    {
        SetPageContext();
        return View();
    }

    [HttpGet]
    public IActionResult Reports()
    {
        SetPageContext();
        return View();
    }

    private void SetPageContext()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var user = userId is null ? null : _db.Users.AsNoTracking().FirstOrDefault(u => u.Id == userId && u.IsActive);
        var garden = user?.AssignedGardenId is int gardenId
            ? _db.Gardens.AsNoTracking().FirstOrDefault(g => g.Id == gardenId && !g.IsDeleted)
            : null;

        ViewBag.CurrentUserName = user?.FullName ?? User.Identity?.Name ?? "Người dùng";
        ViewBag.CurrentUserRole = User.IsInRole("SystemAdmin") ? "Quản trị hệ thống" : "Nông hộ";
        ViewBag.GardenName = garden?.Name ?? "Chưa được gán vườn";
        ViewBag.GardenLocation = garden?.Location ?? "";
        ViewBag.GardenElevation = garden?.ElevationMeters;
    }

    // JSON endpoints for the Farmer Razor pages. They use the same Identity cookie
    // as the site, so the browser does not need to manage a second JWT.
    [HttpGet]
    public async Task<IActionResult> DashboardData(CancellationToken cancellationToken)
    {
        var gardenId = await GetGardenIdAsync(cancellationToken);
        var garden = await _db.Gardens.AsNoTracking().FirstOrDefaultAsync(g => g.Id == gardenId && !g.IsDeleted, cancellationToken);
        if (garden is null) return NotFound();
        var devices = await _db.Devices.AsNoTracking().Where(d => d.GardenId == gardenId && !d.IsDeleted).ToListAsync(cancellationToken);
        var latest = await _db.TelemetryLogs.AsNoTracking().Where(t => t.GardenId == gardenId)
            .GroupBy(t => t.DeviceId).Select(g => g.OrderByDescending(t => t.Timestamp).First()).ToListAsync(cancellationToken);
        var readings = latest.ToDictionary(t => t.DeviceId);
        var command = await _db.IrrigationCommandLogs.AsNoTracking().Where(c => c.GardenId == gardenId).OrderByDescending(c => c.CommandSentAt).FirstOrDefaultAsync(cancellationToken);
        return Json(new FarmerDashboardDto(garden.Id, garden.Name, garden.Location,
            latest.Count == 0 ? null : latest.Average(t => t.SoilMoisture), latest.Count == 0 ? null : latest.Average(t => t.AirTemp), latest.Count == 0 ? null : latest.Average(t => t.AirHumidity),
            command?.Status, command?.Action, await _db.AlertLogs.CountAsync(a => a.GardenId == gardenId && !a.IsAcknowledged, cancellationToken),
            devices.Select(d => new FarmerDeviceDto(d.Id, d.DeviceCode, d.DeviceType, d.Status,
                readings.TryGetValue(d.DeviceCode, out var reading) ? reading.Timestamp : null,
                readings.TryGetValue(d.DeviceCode, out reading) ? reading.SoilMoisture : null,
                readings.TryGetValue(d.DeviceCode, out reading) ? reading.AirTemp : null,
                readings.TryGetValue(d.DeviceCode, out reading) ? reading.AirHumidity : null)).ToList()));
    }

    [HttpGet]
    public async Task<IActionResult> AlertsData(bool? acknowledged, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default)
    {
        var gardenId = await GetGardenIdAsync(cancellationToken); page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100);
        var query = _db.AlertLogs.AsNoTracking().Where(a => a.GardenId == gardenId);
        if (acknowledged.HasValue) query = query.Where(a => a.IsAcknowledged == acknowledged.Value);
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(a => a.IsAcknowledged).ThenByDescending(a => a.TriggeredAt).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(a => new FarmerAlertDto(a.Id, a.DeviceId, a.AlertType, a.Message, a.Severity, a.IsAcknowledged, a.TriggeredAt, a.AcknowledgedAt)).ToListAsync(cancellationToken);
        return Json(new PagedResult<FarmerAlertDto>(items, total, page, pageSize));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AcknowledgeAlert(long id, CancellationToken cancellationToken)
    {
        var gardenId = await GetGardenIdAsync(cancellationToken);
        var alert = await _db.AlertLogs.FirstOrDefaultAsync(a => a.Id == id && a.GardenId == gardenId, cancellationToken);
        if (alert is null) return NotFound();
        if (!alert.IsAcknowledged) { alert.IsAcknowledged = true; alert.AcknowledgedAt = DateTime.UtcNow; alert.AcknowledgedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier); await _db.SaveChangesAsync(cancellationToken); }
        return NoContent();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateIrrigationCommand([FromBody] FarmerIrrigationRequest request, CancellationToken cancellationToken)
    {
        if (request.RelayId is < 1 or > 16 || request.DurationSec is < 1 or > 2700 || request.Action is not ("ON" or "OFF")) return BadRequest(new { message = "Invalid relay, action, or duration." });
        var gardenId = await GetGardenIdAsync(cancellationToken);
        var device = await _db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.DeviceCode == request.DeviceId && d.GardenId == gardenId && !d.IsDeleted && d.Status == "Active", cancellationToken);
        if (device is null) return NotFound(new { message = "Active device not found in your garden." });
        if (await _db.IrrigationCommandLogs.AnyAsync(c => c.GardenId == gardenId && c.DeviceId == request.DeviceId && c.RelayId == request.RelayId && c.Action == "ON" && c.CommandSentAt >= DateTime.UtcNow.AddMinutes(-1) && c.Status == "Pending", cancellationToken)) return Conflict(new { message = "A command for this relay is already pending." });
        var commandId = $"CMD-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
        _db.IrrigationCommandLogs.Add(new IrrigationCommandLog { CommandId = commandId, GardenId = gardenId, DeviceId = request.DeviceId, RelayId = request.RelayId, Action = request.Action, DurationSec = request.DurationSec, Status = "Pending", CommandSource = "Manual", RequestedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier), CommandSentAt = DateTime.UtcNow });
        await _db.SaveChangesAsync(cancellationToken);
        await _mqtt.PublishIrrigationCommandAsync(gardenId, request.DeviceId, new IrrigationCommandDto { CommandId = commandId, RelayId = request.RelayId, Action = request.Action, DurationSec = request.DurationSec }, cancellationToken);
        return Accepted(new IrrigationCommandResponse(commandId, "Pending"));
    }

    [HttpGet]
    public async Task<IActionResult> EnvironmentReport(DateTime from, DateTime to, CancellationToken cancellationToken)
    {
        if (from == default || to == default || to < from || to - from > TimeSpan.FromDays(92)) return BadRequest(new { message = "Choose a valid range up to 92 days." });
        var gardenId = await GetGardenIdAsync(cancellationToken);
        var points = await _db.TelemetryLogs.AsNoTracking().Where(t => t.GardenId == gardenId && t.Timestamp >= from && t.Timestamp <= to).GroupBy(t => t.Timestamp.Date).OrderBy(g => g.Key)
            .Select(g => new EnvironmentReportPoint(g.Key, g.Average(t => (double)t.SoilMoisture), g.Average(t => (double)t.AirTemp), g.Average(t => (double)t.AirHumidity), g.Average(t => (double)t.LightLux))).ToListAsync(cancellationToken);
        return Json(points);
    }

    [HttpGet]
    public async Task<IActionResult> ReportSummary(CancellationToken cancellationToken)
    {
        var gardenId = await GetGardenIdAsync(cancellationToken);
        var periodEndUtc = DateTime.UtcNow;
        var periodStartUtc = periodEndUtc.Date.AddDays(-29);
        var telemetry = _db.TelemetryLogs.AsNoTracking()
            .Where(t => t.GardenId == gardenId && t.Timestamp >= periodStartUtc && t.Timestamp <= periodEndUtc);

        var telemetryCount = await telemetry.CountAsync(cancellationToken);
        var validTelemetryCount = await telemetry.CountAsync(t =>
            t.SoilMoisture >= 0 && t.SoilMoisture <= 100 &&
            t.AirHumidity >= 0 && t.AirHumidity <= 100 &&
            t.AirTemp >= -40 && t.AirTemp <= 85, cancellationToken);
        var alertQuery = _db.AlertLogs.AsNoTracking()
            .Where(a => !a.IsDeleted && a.GardenId == gardenId && a.TriggeredAt >= periodStartUtc && a.TriggeredAt <= periodEndUtc);
        var commandQuery = _db.IrrigationCommandLogs.AsNoTracking()
            .Where(c => !c.IsDeleted && c.GardenId == gardenId && c.CommandSentAt >= periodStartUtc && c.CommandSentAt <= periodEndUtc);

        return Json(new FarmerReportSummaryDto(
            periodStartUtc,
            periodEndUtc,
            telemetryCount,
            telemetryCount == 0 ? null : Math.Round(await telemetry.AverageAsync(t => (double)t.AirTemp, cancellationToken), 1),
            telemetryCount == 0 ? null : Math.Round(await telemetry.AverageAsync(t => (double)t.SoilMoisture, cancellationToken), 1),
            telemetryCount == 0 ? null : Math.Round(await telemetry.AverageAsync(t => (double)t.AirHumidity, cancellationToken), 1),
            telemetryCount == 0 ? null : Math.Round(validTelemetryCount * 100d / telemetryCount, 1),
            await alertQuery.CountAsync(cancellationToken),
            await alertQuery.CountAsync(a => a.IsAcknowledged, cancellationToken),
            await commandQuery.CountAsync(c => c.Status == "SUCCESS", cancellationToken)));
    }

    [HttpGet]
    public async Task<IActionResult> JournalsData(DateTime? from, DateTime? to, int? parcelId, CancellationToken cancellationToken)
    {
        var gardenId = await GetGardenIdAsync(cancellationToken); var query = _db.FarmingJournals.AsNoTracking().Where(j => j.GardenId == gardenId && !j.IsDeleted);
        if (from.HasValue) query = query.Where(j => j.EntryDate >= from); if (to.HasValue) query = query.Where(j => j.EntryDate <= to); if (parcelId.HasValue) query = query.Where(j => j.ParcelId == parcelId);
        return Json(await query.OrderByDescending(j => j.EntryDate).Take(200).Select(j => new FarmerJournalDto(j.Id, j.ParcelId, j.EntryDate, j.ActivityType, j.Notes, j.PhotoUrl, j.UserId)).ToListAsync(cancellationToken));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateJournal([FromBody] UpsertFarmerJournalRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.ActivityType) || request.ActivityType.Length > 100) return BadRequest(new { message = "An activity type is required." });
        var gardenId = await GetGardenIdAsync(cancellationToken);
        if (request.ParcelId.HasValue && !await _db.Parcels.AnyAsync(p => p.Id == request.ParcelId && p.GardenId == gardenId && !p.IsDeleted, cancellationToken)) return BadRequest(new { message = "The parcel is not in your garden." });
        var entry = new FarmingJournal { GardenId = gardenId, ParcelId = request.ParcelId, UserId = User.FindFirstValue(ClaimTypes.NameIdentifier), EntryDate = request.EntryDate == default ? DateTime.UtcNow : request.EntryDate, ActivityType = request.ActivityType.Trim(), Notes = request.Notes?.Trim(), PhotoUrl = request.PhotoUrl?.Trim(), CreatedAt = DateTime.UtcNow };
        _db.FarmingJournals.Add(entry); await _db.SaveChangesAsync(cancellationToken);
        return CreatedAtAction(nameof(JournalsData), new FarmerJournalDto(entry.Id, entry.ParcelId, entry.EntryDate, entry.ActivityType, entry.Notes, entry.PhotoUrl, entry.UserId));
    }

    [HttpPut]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateJournal(long id, [FromBody] UpsertFarmerJournalRequest request, CancellationToken cancellationToken)
    {
        var gardenId = await GetGardenIdAsync(cancellationToken); var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var entry = await _db.FarmingJournals.FirstOrDefaultAsync(j => j.Id == id && j.GardenId == gardenId && j.UserId == userId && !j.IsDeleted, cancellationToken);
        if (entry is null) return NotFound(); if (string.IsNullOrWhiteSpace(request.ActivityType) || request.ActivityType.Length > 100) return BadRequest(new { message = "An activity type is required." });
        if (request.ParcelId.HasValue && !await _db.Parcels.AnyAsync(p => p.Id == request.ParcelId && p.GardenId == gardenId && !p.IsDeleted, cancellationToken)) return BadRequest(new { message = "The parcel is not in your garden." });
        entry.ParcelId = request.ParcelId; entry.EntryDate = request.EntryDate == default ? entry.EntryDate : request.EntryDate; entry.ActivityType = request.ActivityType.Trim(); entry.Notes = request.Notes?.Trim(); entry.PhotoUrl = request.PhotoUrl?.Trim(); entry.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken); return NoContent();
    }

    [HttpDelete]
    [ValidateAntiForgeryToken]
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
        if (gardenId.HasValue)
        {
            return gardenId.Value;
        }

        // System administrators are not ordinarily assigned to a garden. Until the
        // UI adds a garden picker, show the first active garden as an admin preview.
        if (User.IsInRole("SystemAdmin"))
        {
            var fallbackGardenId = await _db.Gardens.Where(g => !g.IsDeleted).OrderBy(g => g.Id).Select(g => (int?)g.Id).FirstOrDefaultAsync(cancellationToken);
            if (fallbackGardenId.HasValue)
            {
                return fallbackGardenId.Value;
            }
        }

        throw new InvalidOperationException("The farmer is not assigned to a garden.");
    }
}

public sealed record FarmerDashboardDto(int GardenId, string GardenName, string? Location, double? SoilMoisture, double? AirTemperature, double? AirHumidity, string? LatestCommandStatus, string? LatestCommandAction, int UnacknowledgedAlertCount, IReadOnlyList<FarmerDeviceDto> Devices);
public sealed record FarmerDeviceDto(int Id, string DeviceCode, string? DeviceType, string Status, DateTime? LastReadingAt, double? SoilMoisture, double? AirTemperature, double? AirHumidity);
public sealed record FarmerAlertDto(long Id, string? DeviceId, string AlertType, string Message, string Severity, bool IsAcknowledged, DateTime TriggeredAt, DateTime? AcknowledgedAt);
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize);
public sealed record FarmerIrrigationRequest(string DeviceId, int RelayId, string Action, int DurationSec);
public sealed record IrrigationCommandResponse(string CommandId, string Status);
public sealed record EnvironmentReportPoint(DateTime Date, double SoilMoisture, double AirTemperature, double AirHumidity, double LightLux);
public sealed record FarmerReportSummaryDto(DateTime PeriodStartUtc, DateTime PeriodEndUtc, int TelemetryCount, double? AverageAirTemperature, double? AverageSoilMoisture, double? AverageAirHumidity, double? SensorDataQuality, int AlertCount, int AcknowledgedAlertCount, int SuccessfulCommandCount);
public sealed record FarmerJournalDto(long Id, int? ParcelId, DateTime EntryDate, string ActivityType, string? Notes, string? PhotoUrl, string? UserId);
public sealed record UpsertFarmerJournalRequest(int? ParcelId, DateTime EntryDate, string ActivityType, string? Notes, string? PhotoUrl);
