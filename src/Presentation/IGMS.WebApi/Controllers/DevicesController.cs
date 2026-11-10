using IGMS.Domain.Entities;
using IGMS.WebApi.Models;
using IGMS.WebApi.Services;
using IGMS.Application.DTOs;
using IGMS.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IGMS.WebApi.Controllers;

/// <summary>
/// CRUD controller for Device management.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "SystemAdmin,FarmManager")]
public class DevicesController : ControllerBase
{
    private readonly IGMSDbContext _dbContext;

    public DevicesController(IGMSDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    [HttpGet]
    [Authorize(Roles = "SystemAdmin,FarmManager")]
    public async Task<IActionResult> GetAll([FromQuery] int? gardenId)
    {
        var query = _dbContext.Devices.Where(d => !d.IsDeleted && !d.Garden.IsDeleted);

        if (User.IsInRole("FarmManager"))
        {
            if (!int.TryParse(User.FindFirst("garden_id")?.Value, out var assignedGardenId)) return Forbid();
            if (gardenId.HasValue && gardenId.Value != assignedGardenId) return Forbid();
            query = query.Where(d => d.GardenId == assignedGardenId && !d.IsDeleted);
        }

        if (gardenId.HasValue)
            query = query.Where(d => d.GardenId == gardenId.Value);

        var devices = await query.ToListAsync();
        return Ok(devices.Select(ToResponse));
    }

    [HttpGet("assignable")]
    [Authorize(Roles = "FarmManager")]
    public async Task<ActionResult<IReadOnlyList<ParcelDeviceDto>>> GetAssignable(
        [FromQuery] int gardenId,
        [FromQuery] int? parcelId,
        CancellationToken cancellationToken)
    {
        var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        var assignedGardenId = int.TryParse(User.FindFirst("garden_id")?.Value, out var id) ? id : (int?)null;
        var canManageGarden = await _dbContext.Gardens.AnyAsync(g => !g.IsDeleted && g.Id == gardenId &&
            ((userId != null && g.CreatedBy == userId) || (assignedGardenId.HasValue && g.Id == assignedGardenId.Value)),
            cancellationToken);
        if (!canManageGarden) return Forbid();

        var devices = await _dbContext.Devices.AsNoTracking()
            .Where(d => d.GardenId == gardenId && !d.IsDeleted &&
                        (d.ParcelId == null || d.ParcelId == parcelId))
            .OrderBy(d => d.DeviceCode)
            .Select(d => new ParcelDeviceDto
            {
                Id = d.Id,
                GardenId = d.GardenId,
                DeviceCode = d.DeviceCode,
                DeviceType = d.DeviceType,
                Status = d.Status,
                ParcelId = d.ParcelId,
                InstallDate = d.InstallDate,
                FirmwareVersion = d.FirmwareVersion,
                Description = d.Description
            })
            .ToListAsync(cancellationToken);

        return Ok(devices);
    }

    [HttpGet("{id}")]
    [Authorize(Roles = "SystemAdmin,FarmManager")]
    public async Task<IActionResult> GetById(int id)
    {
        if (User.IsInRole("FarmManager") &&
            (!int.TryParse(User.FindFirst("garden_id")?.Value, out var assignedGardenId) ||
             !await _dbContext.Devices.AnyAsync(d => d.Id == id && d.GardenId == assignedGardenId && !d.IsDeleted)))
            return Forbid();

        var device = await _dbContext.Devices
            .FirstOrDefaultAsync(d => d.Id == id && !d.IsDeleted && !d.Garden.IsDeleted);

        if (device == null) return NotFound();
        return Ok(ToResponse(device));
    }

    [HttpPost]
    [Authorize(Roles = "SystemAdmin")]
    public async Task<IActionResult> Create([FromBody] DeviceMutationRequest request)
    {
        var error = await ValidateAsync(request);
        if (error != null) return error;
        if (request.Status == "Active") return BadRequest(new { message = "Connection status must be established by telemetry." });
        var device = new Device
        {
            DeviceCode = request.DeviceCode, DeviceType = request.DeviceType.Trim(),
            GardenId = request.GardenId, Description = request.Description?.Trim(),
            FirmwareVersion = request.FirmwareVersion?.Trim(), Status = request.Status,
            CreatedAt = DateTime.UtcNow, CreatedBy = User.Identity?.Name
        };
        _dbContext.Devices.Add(device);
        ApiAudit.Add(_dbContext, HttpContext, "CREATE", $"Đăng ký thiết bị {device.DeviceCode}; vườn #{device.GardenId} qua API.");
        await _dbContext.SaveChangesAsync();
        return CreatedAtAction(nameof(GetById), new { id = device.Id }, ToResponse(device));
    }

    [HttpPut("{id}")]
    [Authorize(Roles = "SystemAdmin")]
    public async Task<IActionResult> Update(int id, [FromBody] DeviceMutationRequest request)
    {
        var existing = await _dbContext.Devices.FirstOrDefaultAsync(d => d.Id == id && !d.IsDeleted && !d.Garden.IsDeleted);
        if (existing == null) return NotFound();
        if (existing.DeviceCode != request.DeviceCode)
            return BadRequest(new { message = "Device code cannot be changed after registration." });
        if (existing.ParcelId.HasValue && existing.GardenId != request.GardenId)
            return BadRequest(new { message = "Detach the device from its parcel before changing garden." });
        var error = await ValidateAsync(request, id);
        if (error != null) return error;
        if (request.Status == "Active" && existing.Status != "Active")
            return BadRequest(new { message = "Connection status must be established by telemetry." });
        existing.DeviceType = request.DeviceType.Trim();
        existing.GardenId = request.GardenId;
        existing.Status = request.Status;
        existing.FirmwareVersion = request.FirmwareVersion?.Trim();
        existing.Description = request.Description?.Trim();
        existing.UpdatedAt = DateTime.UtcNow;
        existing.UpdatedBy = User.Identity?.Name;
        ApiAudit.Add(_dbContext, HttpContext, "UPDATE", $"Cập nhật thiết bị {existing.DeviceCode}; vườn #{existing.GardenId} qua API.");
        await _dbContext.SaveChangesAsync();
        return Ok(ToResponse(existing));
    }

    [HttpDelete("{id}")]
    [Authorize(Roles = "SystemAdmin")]
    public async Task<IActionResult> Delete(int id)
    {
        var device = await _dbContext.Devices.FirstOrDefaultAsync(d => d.Id == id && !d.IsDeleted && !d.Garden.IsDeleted);
        if (device == null) return NotFound();
        device.IsDeleted = true;
        device.UpdatedAt = DateTime.UtcNow;
        device.UpdatedBy = User.Identity?.Name;
        ApiAudit.Add(_dbContext, HttpContext, "DELETE", $"Xóa thiết bị {device.DeviceCode} qua API.");
        await _dbContext.SaveChangesAsync();
        return NoContent();
    }

    private static ParcelDeviceDto ToResponse(Device device) => new()
    {
        Id = device.Id, GardenId = device.GardenId, ParcelId = device.ParcelId,
        DeviceCode = device.DeviceCode, DeviceType = device.DeviceType, Status = device.Status,
        FirmwareVersion = device.FirmwareVersion, Description = device.Description, InstallDate = device.InstallDate
    };

    private async Task<IActionResult?> ValidateAsync(DeviceMutationRequest request, int? id = null)
    {
        if (!await _dbContext.Gardens.AnyAsync(g => g.Id == request.GardenId && !g.IsDeleted))
            return UnprocessableEntity(new { message = "Garden does not exist or is deleted." });
        if (await _dbContext.Devices.AnyAsync(d => d.DeviceCode == request.DeviceCode && (!id.HasValue || d.Id != id.Value)))
            return Conflict(new { message = "Device code is already registered, including deleted devices." });
        return null;
    }
}
