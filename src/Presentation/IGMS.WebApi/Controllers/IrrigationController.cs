using IGMS.Application.DTOs;
using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using IGMS.Persistence;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IGMS.WebApi.Controllers;

/// <summary>
/// Controller for triggering manual irrigation commands via MQTT.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "SystemAdmin,FarmManager")]
public class IrrigationController : ControllerBase
{
    private readonly IMqttService _mqttService;
    private readonly IGMSDbContext _dbContext;
    private readonly ILogger<IrrigationController> _logger;

    public IrrigationController(IMqttService mqttService, IGMSDbContext dbContext, ILogger<IrrigationController> logger)
    {
        _mqttService = mqttService;
        _dbContext = dbContext;
        _logger = logger;
    }

    /// <summary>
    /// Triggers a manual irrigation command to a specific device.
    /// Publishes MQTT message to igms/actuator/{gardenId}/{deviceId}/command
    /// </summary>
    [HttpPost("trigger")]
    public async Task<IActionResult> TriggerIrrigation([FromBody] TriggerIrrigationRequest request)
    {
        if (request.RelayId is < 1 or > 16 || request.DurationSec is < 1 or > 2700 || request.Action is not ("ON" or "OFF"))
            return BadRequest(new { message = "Invalid relay, action, or duration." });

        var gardenQuery = _dbContext.Gardens.Where(g => !g.IsDeleted && g.Id == request.GardenId);
        if (User.IsInRole("FarmManager"))
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            gardenQuery = _dbContext.ManagedGardens(userId).Where(g => g.Id == request.GardenId);
        }
        if (!await gardenQuery.AnyAsync()) return Forbid();
        var device = await _dbContext.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.DeviceCode == request.DeviceId && d.GardenId == request.GardenId && !d.IsDeleted && d.Status == "Active");
        if (device is null)
            return NotFound(new { message = "Active device not found in the selected garden." });

        var commandId = $"CMD-{Guid.NewGuid().ToString("N")[..8].ToUpper()}";

        var command = new IrrigationCommandDto
        {
            CommandId = commandId,
            RelayId = request.RelayId,
            Action = request.Action,
            DurationSec = request.DurationSec
        };

        // Log the command to database
        var commandLog = new IrrigationCommandLog
        {
            CommandId = commandId,
            DeviceId = request.DeviceId,
            GardenId = request.GardenId,
            ParcelId = device.ParcelId,
            RelayId = request.RelayId,
            Action = request.Action,
            DurationSec = request.DurationSec,
            Status = "Pending",
            CommandSource = "Manual",
            RequestedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier),
            CommandSentAt = DateTime.UtcNow
        };

        _dbContext.IrrigationCommandLogs.Add(commandLog);
        await _dbContext.SaveChangesAsync();

        // Publish to MQTT
        await _mqttService.PublishIrrigationCommandAsync(request.GardenId, request.DeviceId, command);

        _logger.LogInformation("Manual irrigation command {CommandId} dispatched to {DeviceId}", commandId, request.DeviceId);

        return Ok(new { commandId, status = "Pending", message = "Irrigation command dispatched" });
    }
}

public class TriggerIrrigationRequest
{
    public int GardenId { get; set; }
    public string DeviceId { get; set; } = string.Empty;
    public int RelayId { get; set; } = 1;
    public string Action { get; set; } = "ON";
    public int DurationSec { get; set; } = 900;
}
