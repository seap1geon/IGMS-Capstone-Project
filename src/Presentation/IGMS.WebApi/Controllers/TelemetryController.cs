using IGMS.Application.DTOs;
using IGMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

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
    private readonly ILogger<TelemetryController> _logger;

    public TelemetryController(ITelemetryRepository telemetryRepository, ILogger<TelemetryController> logger)
    {
        _telemetryRepository = telemetryRepository;
        _logger = logger;
    }

    /// <summary>
    /// Gets telemetry data for a specific garden within a date range.
    /// </summary>
    [HttpGet("garden/{gardenId}")]
    public async Task<IActionResult> GetByGarden(int gardenId, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var data = await _telemetryRepository.GetByGardenIdAsync(gardenId, from, to);
        return Ok(data);
    }

    /// <summary>
    /// Gets telemetry data for a specific device within a date range.
    /// </summary>
    [HttpGet("device/{deviceId}")]
    public async Task<IActionResult> GetByDevice(string deviceId, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var data = await _telemetryRepository.GetByDeviceIdAsync(deviceId, from, to);
        return Ok(data);
    }

    /// <summary>
    /// Gets the latest telemetry reading for a specific device.
    /// </summary>
    [HttpGet("device/{deviceId}/latest")]
    public async Task<IActionResult> GetLatest(string deviceId)
    {
        var data = await _telemetryRepository.GetLatestByDeviceIdAsync(deviceId);
        if (data == null) return NotFound();
        return Ok(data);
    }
}
