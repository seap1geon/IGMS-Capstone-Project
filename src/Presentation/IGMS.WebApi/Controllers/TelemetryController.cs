using IGMS.Application.DTOs;
using IGMS.Application.Interfaces;
using IGMS.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace IGMS.WebApi.Controllers;

/// <summary>
/// Controller for querying telemetry data from sensor devices.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "SystemAdmin,FarmManager")]
public class TelemetryController : ControllerBase
{
    private readonly ITelemetryRepository _telemetryRepository;
    private readonly IGMSDbContext _dbContext;
    private readonly ILogger<TelemetryController> _logger;

    public TelemetryController(ITelemetryRepository telemetryRepository, IGMSDbContext dbContext, ILogger<TelemetryController> logger)
    {
        _telemetryRepository = telemetryRepository;
        _dbContext = dbContext;
        _logger = logger;
    }

    /// <summary>
    /// Gets telemetry data for a specific garden within a date range.
    /// </summary>
    [HttpGet("garden/{gardenId}")]
    public async Task<IActionResult> GetByGarden(int gardenId, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        if (!await CanAccessGardenAsync(gardenId)) return Forbid();
        var data = await _telemetryRepository.GetByGardenIdAsync(gardenId, from, to);
        return Ok(data);
    }

    /// <summary>
    /// Gets telemetry data for a specific device within a date range.
    /// </summary>
    [HttpGet("device/{deviceId}")]
    public async Task<IActionResult> GetByDevice(string deviceId, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        if (!await CanAccessDeviceAsync(deviceId)) return Forbid();
        var data = await _telemetryRepository.GetByDeviceIdAsync(deviceId, from, to);
        return Ok(data);
    }

    /// <summary>
    /// Gets the latest telemetry reading for a specific device.
    /// </summary>
    [HttpGet("device/{deviceId}/latest")]
    public async Task<IActionResult> GetLatest(string deviceId)
    {
        if (!await CanAccessDeviceAsync(deviceId)) return Forbid();
        var data = await _telemetryRepository.GetLatestByDeviceIdAsync(deviceId);
        if (data == null) return NotFound();
        return Ok(data);
    }

    [HttpGet("garden/{gardenId}/latest")]
    public async Task<IActionResult> GetLatestByGarden(int gardenId, CancellationToken cancellationToken)
    {
        if (!await CanAccessGardenAsync(gardenId)) return Forbid();

        var latest = await _dbContext.TelemetryLogs.AsNoTracking()
            .Where(t => t.GardenId == gardenId)
            .GroupBy(t => t.DeviceId)
            .Select(g => g.OrderByDescending(t => t.Timestamp).First())
            .ToListAsync(cancellationToken);

        return Ok(latest.Select(t => new TelemetryDto
        {
            DeviceId = t.DeviceId,
            GardenId = t.GardenId,
            Timestamp = t.Timestamp,
            SoilMoisture = t.SoilMoisture,
            AirTemp = t.AirTemp,
            AirHumidity = t.AirHumidity,
            LightLux = t.LightLux,
            BatteryPct = t.BatteryPct,
            RssiDbm = t.RssiDbm,
            DataSource = t.DataSource
        }));
    }

    [HttpGet("latest")]
    public async Task<IActionResult> GetLatestForManagedGardens(CancellationToken cancellationToken)
    {
        var gardenIds = await GetAccessibleGardenIdsAsync(cancellationToken);
        if (gardenIds.Count == 0) return Ok(Array.Empty<TelemetryDto>());

        var latest = await _dbContext.TelemetryLogs.AsNoTracking()
            .Where(t => gardenIds.Contains(t.GardenId))
            .GroupBy(t => t.DeviceId)
            .Select(g => g.OrderByDescending(t => t.Timestamp).First())
            .ToListAsync(cancellationToken);

        return Ok(latest.Select(t => new TelemetryDto
        {
            DeviceId = t.DeviceId,
            GardenId = t.GardenId,
            Timestamp = t.Timestamp,
            SoilMoisture = t.SoilMoisture,
            AirTemp = t.AirTemp,
            AirHumidity = t.AirHumidity,
            LightLux = t.LightLux,
            BatteryPct = t.BatteryPct,
            RssiDbm = t.RssiDbm,
            DataSource = t.DataSource
        }));
    }

    private async Task<bool> CanAccessGardenAsync(int gardenId)
    {
        if (User.IsInRole("SystemAdmin")) return true;
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var assignedGardenId = int.TryParse(User.FindFirst("garden_id")?.Value, out var id) ? id : (int?)null;
        return await _dbContext.Gardens.AnyAsync(g => g.Id == gardenId && !g.IsDeleted &&
            ((assignedGardenId.HasValue && assignedGardenId.Value == g.Id) || (userId != null && g.CreatedBy == userId)));
    }

    private async Task<bool> CanAccessDeviceAsync(string deviceCode)
    {
        var deviceGardenId = await _dbContext.Devices.AsNoTracking()
            .Where(d => d.DeviceCode == deviceCode && !d.IsDeleted)
            .Select(d => (int?)d.GardenId)
            .FirstOrDefaultAsync();
        return deviceGardenId.HasValue && await CanAccessGardenAsync(deviceGardenId.Value);
    }

    private async Task<List<int>> GetAccessibleGardenIdsAsync(CancellationToken cancellationToken)
    {
        if (User.IsInRole("SystemAdmin"))
        {
            return await _dbContext.Gardens.AsNoTracking()
                .Where(g => !g.IsDeleted)
                .Select(g => g.Id)
                .ToListAsync(cancellationToken);
        }
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var assignedGardenId = int.TryParse(User.FindFirst("garden_id")?.Value, out var id) ? id : (int?)null;
        return await _dbContext.Gardens.AsNoTracking()
            .Where(g => !g.IsDeleted && ((assignedGardenId.HasValue && g.Id == assignedGardenId.Value) || (userId != null && g.CreatedBy == userId)))
            .Select(g => g.Id)
            .Distinct()
            .ToListAsync(cancellationToken);
    }
}
