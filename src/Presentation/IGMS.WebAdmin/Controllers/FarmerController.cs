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
[NonController]
internal class LegacyFarmerDataController : Controller
{
    private readonly IGMSDbContext _db;
    private readonly IMqttService _mqtt;

    public LegacyFarmerDataController(IGMSDbContext db, IMqttService mqtt)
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
        var nowUtc = DateTime.UtcNow;
        return Json(new FarmerDashboardDto(garden.Id, garden.Name, garden.Location,
            latest.Count == 0 ? null : latest.Average(t => t.SoilMoisture), latest.Count == 0 ? null : latest.Average(t => t.AirTemp), latest.Count == 0 ? null : latest.Average(t => t.AirHumidity),
            command?.Status, command?.Action, await _db.AlertLogs.CountAsync(a => a.GardenId == gardenId && !a.IsAcknowledged, cancellationToken),
            devices.Select(d => {
                DateTime? lastTelemetryUtc = readings.TryGetValue(d.DeviceCode, out var reading)
                    ? DateTime.SpecifyKind(reading.Timestamp, DateTimeKind.Utc)
                    : null;
                bool isOnline = !string.Equals(d.Status, "Disabled", StringComparison.OrdinalIgnoreCase)
                    && lastTelemetryUtc.HasValue
                    && (nowUtc - lastTelemetryUtc.Value) <= MonitoringRules.OnlineWindow;
                var (lightLow, lightHigh) = DeviceConfigPayloads.NormalizeLightThresholds(d.LightThresholdLow, d.LightThresholdHigh);
                return new FarmerDeviceDto(d.Id, d.DeviceCode, d.DeviceType, d.Status,
                    lastTelemetryUtc,
                    reading?.SoilMoisture,
                    reading?.AirTemp,
                    reading?.AirHumidity,
                    reading?.LightLux,
                    reading?.BatteryPct,
                    reading?.RssiDbm,
                    IsOnline: isOnline,
                    LastTelemetryUtc: lastTelemetryUtc,
                    SwitchMode: MonitoringRules.NormalizeSwitchMode(d.HardwareSwitchMode) ?? "AUTO",
                    LightStatus: MonitoringRules.NormalizeRelayStatus(d.HardwareLightStatus) ?? "OFF",
                    LightThresholdLow: lightLow,
                    LightThresholdHigh: lightHigh,
                    IsAutoLightEnabled: d.IsAutoLightEnabled,
                    DataSource: reading?.DataSource);
            }).ToList(),
            Parcels: null,
            LightLux: latest.Count == 0 ? null : latest.Average(t => t.LightLux)));
    }

    [HttpGet]
    public async Task<IActionResult> RecentTelemetry(int count = 10, CancellationToken cancellationToken = default)
    {
        var gardenId = await GetGardenIdAsync(cancellationToken);
        count = Math.Clamp(count, 1, 50);
        var logs = await _db.TelemetryLogs.AsNoTracking()
            .Where(t => t.GardenId == gardenId && !t.IsDeleted)
            .OrderByDescending(t => t.Id)
            .Take(count)
            .Select(t => new
            {
                deviceId = t.DeviceId,
                timestamp = t.Timestamp.Date == new DateTime(2026, 11, 4) ? t.CreatedAt : t.Timestamp,
                soilMoisture = t.SoilMoisture,
                airTemp = t.AirTemp,
                airHumidity = t.AirHumidity,
                lightLux = t.LightLux,
                batteryPct = t.BatteryPct,
                rssiDbm = t.RssiDbm
            })
            .ToListAsync(cancellationToken);

        var latestCmd = await _db.IrrigationCommandLogs.AsNoTracking()
            .Where(c => c.GardenId == gardenId)
            .OrderByDescending(c => c.CommandSentAt)
            .FirstOrDefaultAsync(cancellationToken);
        var pumpStatus = OperationalReporting.PumpStatus(latestCmd, DateTime.UtcNow);

        return Json(new { logs, defaultPumpStatus = pumpStatus });
    }

    [HttpGet]
    public async Task<IActionResult> AlertsData(bool? acknowledged, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default)
    {
        var gardenId = await GetGardenIdAsync(cancellationToken); page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100);
        var query = _db.AlertLogs.AsNoTracking().Where(a => a.GardenId == gardenId);
        if (acknowledged.HasValue) query = query.Where(a => a.IsAcknowledged == acknowledged.Value);
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(a => a.IsAcknowledged).ThenByDescending(a => a.TriggeredAt).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(a => new FarmerAlertDto(a.Id, a.DeviceId, a.AlertType, a.Message, a.Severity, a.IsAcknowledged, a.TriggeredAt, a.AcknowledgedAt, a.AcknowledgedByUserId)).ToListAsync(cancellationToken);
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
        if (request.RelayId is < 1 or > 16 || request.DurationSec is < 1 or > 2700 || request.Action is not ("ON" or "OFF")) return BadRequest(new { message = "Thông số relay, thao tác hoặc thời lượng không hợp lệ." });
        var gardenId = await GetGardenIdAsync(cancellationToken);
        var device = await _db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.DeviceCode == request.DeviceId && d.GardenId == gardenId && !d.IsDeleted && d.Status == "Active", cancellationToken);
        if (device is null) return NotFound(new { message = "Không tìm thấy thiết bị đang hoạt động trong vườn của bạn." });
        if (await _db.IrrigationCommandLogs.AnyAsync(c => c.GardenId == gardenId && c.DeviceId == request.DeviceId && c.RelayId == request.RelayId && c.Action == "ON" && c.CommandSentAt >= DateTime.UtcNow.AddMinutes(-1) && c.Status == "Pending", cancellationToken)) return Conflict(new { message = "Lệnh tưới cho kênh này đang chờ xử lý." });
        var commandId = $"CMD-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
        _db.IrrigationCommandLogs.Add(new IrrigationCommandLog { CommandId = commandId, GardenId = gardenId, DeviceId = request.DeviceId, RelayId = request.RelayId, Action = request.Action, DurationSec = request.DurationSec, Status = "Pending", CommandSource = "Manual", RequestedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier), CommandSentAt = DateTime.UtcNow });
        await _db.SaveChangesAsync(cancellationToken);
        await _mqtt.PublishIrrigationCommandAsync(gardenId, request.DeviceId, new IrrigationCommandDto { CommandId = commandId, RelayId = request.RelayId, Action = request.Action, DurationSec = request.DurationSec }, cancellationToken);
        return Accepted(new IrrigationCommandResponse(commandId, "Pending"));
    }

    [HttpGet]
    public async Task<IActionResult> EnvironmentReport(DateTime from, DateTime to, CancellationToken cancellationToken)
    {
        if (from == default || to == default || to < from || to - from > TimeSpan.FromDays(92)) return BadRequest(new { message = "Vui lòng chọn khoảng thời gian hợp lệ tối đa 92 ngày." });
        var gardenId = await GetGardenIdAsync(cancellationToken);
        var points = await _db.TelemetryLogs.AsNoTracking().Where(t => t.GardenId == gardenId && t.Timestamp >= from && t.Timestamp <= to).GroupBy(t => t.Timestamp.Date).OrderBy(g => g.Key)
            .Select(g => new EnvironmentReportPoint(g.Key, g.Average(t => (double)t.SoilMoisture), g.Average(t => (double)t.AirTemp), g.Average(t => (double)t.AirHumidity), g.Average(t => (double)t.LightLux), 0)).ToListAsync(cancellationToken);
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
        if (string.IsNullOrWhiteSpace(request.ActivityType) || request.ActivityType.Length > 100) return BadRequest(new { message = "Vui lòng nhập loại hoạt động canh tác." });
        var gardenId = await GetGardenIdAsync(cancellationToken);
        if (request.ParcelId.HasValue && !await _db.Parcels.AnyAsync(p => p.Id == request.ParcelId && p.GardenId == gardenId && !p.IsDeleted, cancellationToken)) return BadRequest(new { message = "Lô canh tác không thuộc vườn của bạn." });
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
        if (entry is null) return NotFound(); if (string.IsNullOrWhiteSpace(request.ActivityType) || request.ActivityType.Length > 100) return BadRequest(new { message = "Vui lòng nhập loại hoạt động canh tác." });
        if (request.ParcelId.HasValue && !await _db.Parcels.AnyAsync(p => p.Id == request.ParcelId && p.GardenId == gardenId && !p.IsDeleted, cancellationToken)) return BadRequest(new { message = "Lô canh tác không thuộc vườn của bạn." });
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

        throw new InvalidOperationException("Nông hộ chưa được phân công vào vườn nào.");
    }
}

public sealed record FarmerDashboardDto(int GardenId, string GardenName, string? Location, double? SoilMoisture, double? AirTemperature, double? AirHumidity, string? LatestCommandStatus, string? LatestCommandAction, int UnacknowledgedAlertCount, IReadOnlyList<FarmerDeviceDto> Devices, IReadOnlyList<FarmerParcelDetailDto>? Parcels = null, double? LightLux = null);
public sealed record FarmerDeviceDto(int Id, string DeviceCode, string? DeviceType, string Status, DateTime? LastReadingAt, double? SoilMoisture, double? AirTemperature, double? AirHumidity, double? LightLux = null, int? BatteryPct = null, int? RssiDbm = null, bool IsIrrigating = false, int RemainingDurationSec = 0, string PumpStatus = "OFF", int? ParcelId = null, string? ParcelName = null, bool IsOnline = false, DateTime? LastTelemetryUtc = null, string SwitchMode = "AUTO", string LightStatus = "OFF", double LightThresholdLow = 200.0, double LightThresholdHigh = 500.0, bool IsAutoLightEnabled = true, string? DataSource = null);
public sealed record FarmerParcelDetailDto(int Id, string Name, double? AreaSquareMeters, int? PlantCount, string? SoilType, string? Description, double IrrigationThreshold, string CultivationStatus, IReadOnlyList<string> DeviceCodes, double? AvgSoilMoisture = null, double? AvgAirTemp = null, int TotalDevices = 0, int OnlineDevices = 0, bool IsIrrigating = false);
public sealed record FarmerAlertDto(long Id, string? DeviceId, string AlertType, string Message, string Severity, bool IsAcknowledged, DateTime TriggeredAt, DateTime? AcknowledgedAt, string? AcknowledgedByUserId = null);
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize);
public sealed record FarmerIrrigationRequest(string DeviceId, int RelayId, string Action, int DurationSec);
public sealed record IrrigationCommandResponse(string CommandId, string Status);
public sealed record EnvironmentReportPoint(DateTime Date, double SoilMoisture, double AirTemperature, double AirHumidity, double LightLux, double IrrigationMinutes = 0);
public sealed record FarmerParcelComparisonDto(int ParcelId, string ParcelName, int DeviceCount, double? AverageSoilMoisture, double? AverageAirTemperature, int IrrigationCount, double IrrigationMinutes, int AlertCount, string Status, bool IsLowestSoil = false);
public sealed record FarmerRecentIrrigationDto(string CommandId, string DeviceId, string? ParcelName, int DurationSec, string CommandSource, string Status, DateTime CommandSentAt);
public sealed record FarmerReportSummaryDto(DateTime PeriodStartUtc, DateTime PeriodEndUtc, int TelemetryCount, double? AverageAirTemperature, double? AverageSoilMoisture, double? AverageAirHumidity, double? SensorDataQuality, int AlertCount, int AcknowledgedAlertCount, int SuccessfulCommandCount, double? MinAirTemperature = null, double? MaxAirTemperature = null, double? MinSoilMoisture = null, double? MaxSoilMoisture = null, double? AverageLightLux = null, double? OptimalClimatePercentage = null, int TotalIrrigationCount = 0, double TotalIrrigationMinutes = 0, int AutoIrrigationCount = 0, int ManualIrrigationCount = 0, IReadOnlyList<FarmerParcelComparisonDto>? ParcelComparisons = null, IReadOnlyList<FarmerRecentIrrigationDto>? RecentIrrigations = null, IReadOnlyList<string>? SmartInsights = null);
public sealed record FarmerJournalDto(long Id, int? ParcelId, DateTime EntryDate, string ActivityType, string? Notes, string? PhotoUrl, string? UserId);
public sealed record UpsertFarmerJournalRequest(int? ParcelId, DateTime EntryDate, string ActivityType, string? Notes, string? PhotoUrl);

/// <summary>Renders farmer pages and forwards every data request to WebApi.</summary>
[Route("Farmer/[action]")]
[Authorize(Roles = "Farmer,SystemAdmin")]
public class FarmerController : Controller
{
    private readonly IHttpClientFactory _clients;
    private readonly ILogger<FarmerController> _logger;
    public FarmerController(IHttpClientFactory clients, ILogger<FarmerController> logger) => (_clients, _logger) = (clients, logger);

    [HttpGet, Route("~/Farmer"), Route("~/Farmer/Index")]
    public async Task<IActionResult> Index(CancellationToken ct) { await SetPageContextAsync(ct); return View(); }
    [HttpGet] public async Task<IActionResult> Devices(CancellationToken ct) { await SetPageContextAsync(ct); return View(); }
    [HttpGet] public async Task<IActionResult> Alerts(CancellationToken ct) { await SetPageContextAsync(ct); return View(); }
    [HttpGet]
    public async Task<IActionResult> Diseases(int? parcelId = null, CancellationToken ct = default)
    {
        await SetPageContextAsync(ct);
        ViewBag.SelectedParcelId = parcelId;
        if (parcelId.HasValue) ViewData["FarmAssistantParcelId"] = parcelId.Value;
        return View();
    }
    [HttpGet] public async Task<IActionResult> Reports(CancellationToken ct) { await SetPageContextAsync(ct); return View(); }
    [HttpGet] public Task<IActionResult> DashboardData(CancellationToken ct) => ForwardAsync(HttpMethod.Get, "api/farmer/dashboard", ct);
    [HttpGet]
    public Task<IActionResult> DiseasesData(int? parcelId = null, string? status = null, CancellationToken ct = default)
    {
        var query = new List<string>();
        if (parcelId.HasValue) query.Add($"parcelId={parcelId.Value}");
        if (!string.IsNullOrWhiteSpace(status)) query.Add($"status={Uri.EscapeDataString(status)}");
        var url = query.Count > 0 ? $"api/farmer/diseases?{string.Join("&", query)}" : "api/farmer/diseases";
        return ForwardAsync(HttpMethod.Get, url, ct);
    }
    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> CreateParcelDisease(int parcelId, [FromBody] FarmerCreateDiseaseProxyRequest request, CancellationToken ct) =>
        ForwardAsync(HttpMethod.Post, $"api/farmer/parcels/{parcelId}/diseases", ct, request);
    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> ResolveParcelDisease(int parcelId, long id, [FromBody] FarmerResolveDiseaseProxyRequest? request, CancellationToken ct) =>
        ForwardAsync(HttpMethod.Post, $"api/farmer/parcels/{parcelId}/diseases/{id}/resolve", ct, request ?? new FarmerResolveDiseaseProxyRequest(null, null));
    [HttpGet] public Task<IActionResult> RecentTelemetry(int count = 10, CancellationToken ct = default) => ForwardAsync(HttpMethod.Get, $"api/farmer/telemetry/recent?count={count}", ct);
    [HttpGet] public Task<IActionResult> AlertsData(bool? acknowledged, int page = 1, int pageSize = 10, CancellationToken ct = default) => ForwardAsync(HttpMethod.Get, $"api/farmer/alerts?acknowledged={acknowledged?.ToString().ToLowerInvariant()}&page={page}&pageSize={pageSize}", ct);
    [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> AcknowledgeAlert(long id, bool? unresolve = false, CancellationToken ct = default) => ForwardAsync(HttpMethod.Post, $"api/farmer/alerts/{id}/acknowledge?unresolve={unresolve?.ToString().ToLowerInvariant()}", ct);
    [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> CreateIrrigationCommand([FromBody] FarmerIrrigationRequest request, CancellationToken ct) => ForwardAsync(HttpMethod.Post, "api/farmer/irrigation", ct, request);
    [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> UpdateLightThreshold([FromBody] UpdateLightThresholdDto request, CancellationToken ct) => ForwardAsync(HttpMethod.Post, "api/farmer/config/light-threshold", ct, request);
    [HttpGet] 
    public Task<IActionResult> EnvironmentReport(DateTime from, DateTime to, int? parcelId = null, string? deviceId = null, CancellationToken ct = default)
    {
        var url = $"api/farmer/reports/environment?from={Uri.EscapeDataString(from.ToString("O"))}&to={Uri.EscapeDataString(to.ToString("O"))}";
        if (parcelId.HasValue) url += $"&parcelId={parcelId.Value}";
        if (!string.IsNullOrWhiteSpace(deviceId)) url += $"&deviceId={Uri.EscapeDataString(deviceId)}";
        return ForwardAsync(HttpMethod.Get, url, ct);
    }

    [HttpGet] 
    public Task<IActionResult> ReportSummary(DateTime? from = null, DateTime? to = null, int? parcelId = null, string? deviceId = null, CancellationToken ct = default)
    {
        var url = "api/farmer/reports/summary?";
        if (from.HasValue) url += $"from={Uri.EscapeDataString(from.Value.ToString("O"))}&";
        if (to.HasValue) url += $"to={Uri.EscapeDataString(to.Value.ToString("O"))}&";
        if (parcelId.HasValue) url += $"parcelId={parcelId.Value}&";
        if (!string.IsNullOrWhiteSpace(deviceId)) url += $"deviceId={Uri.EscapeDataString(deviceId)}&";
        url = url.TrimEnd('?', '&');
        return ForwardAsync(HttpMethod.Get, url, ct);
    }
    [HttpGet] public Task<IActionResult> JournalsData(DateTime? from, DateTime? to, int? parcelId, CancellationToken ct) => ForwardAsync(HttpMethod.Get, $"api/farmer/journals?from={from:O}&to={to:O}&parcelId={parcelId}", ct);
    [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> CreateJournal([FromBody] UpsertFarmerJournalRequest request, CancellationToken ct) => ForwardAsync(HttpMethod.Post, "api/farmer/journals", ct, request);
    [HttpPut, ValidateAntiForgeryToken] public Task<IActionResult> UpdateJournal(long id, [FromBody] UpsertFarmerJournalRequest request, CancellationToken ct) => ForwardAsync(HttpMethod.Put, $"api/farmer/journals/{id}", ct, request);
    [HttpDelete, ValidateAntiForgeryToken] public Task<IActionResult> DeleteJournal(long id, CancellationToken ct) => ForwardAsync(HttpMethod.Delete, $"api/farmer/journals/{id}", ct);

    private HttpClient Api()
    {
        var client = _clients.CreateClient("IGMS.WebApi");
        var token = User.FindFirstValue("access_token");
        if (!string.IsNullOrWhiteSpace(token)) client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return client;
    }
    private async Task SetPageContextAsync(CancellationToken ct)
    {
        try
        {
            var context = await Api().GetFromJsonAsync<FarmerContextViewModel>("api/farmer/context", ct);
            if (context is null) return;
            ViewBag.CurrentUserName = context.UserName; ViewBag.CurrentUserRole = context.UserRole;
            ViewBag.GardenName = context.GardenName; ViewBag.GardenLocation = context.GardenLocation; ViewBag.GardenElevation = context.GardenElevation;
        }
        catch (HttpRequestException ex) { _logger.LogWarning(ex, "Unable to load farmer page context from WebApi"); }
    }
    private async Task<IActionResult> ForwardAsync(HttpMethod method, string path, CancellationToken ct, object? payload = null)
    {
        try
        {
            using var request = new HttpRequestMessage(method, path);
            if (Request.Headers.TryGetValue("Idempotency-Key", out var key))
                request.Headers.TryAddWithoutValidation("Idempotency-Key", key.ToArray());
            if (payload is not null) request.Content = System.Net.Http.Json.JsonContent.Create(payload);
            using var response = await Api().SendAsync(request, ct);
            return new ContentResult { StatusCode = (int)response.StatusCode, ContentType = response.Content.Headers.ContentType?.ToString() ?? "application/json", Content = await response.Content.ReadAsStringAsync(ct) };
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Unable to forward farmer request to WebApi: {Path}", path);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "Dịch vụ máy chủ API hiện chưa sẵn sàng." });
        }
    }
}
public sealed record FarmerContextViewModel(string UserName, string UserRole, string? GardenName, string? GardenLocation, double? GardenElevation, bool HasAssignedParcels = true);

public sealed record UpdateLightThresholdDto(string DeviceId, double LowThreshold, double HighThreshold, bool? IsAutoLightEnabled = true);
public sealed record FarmerCreateDiseaseProxyRequest(string DiseaseCode, DateTime DetectedOn, int? AffectedPlants, string Severity, string? Measures, string? IrrigationAction);
public sealed record FarmerResolveDiseaseProxyRequest(string? Note, bool? ResumeAuto);
