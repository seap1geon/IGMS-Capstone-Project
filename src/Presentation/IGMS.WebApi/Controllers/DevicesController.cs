using System.Security.Claims;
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
            var gardens = ManagedGardenIds();
            if (gardenId.HasValue && !await gardens.ContainsAsync(gardenId.Value)) return Forbid();
            query = query.Where(d => gardens.Contains(d.GardenId));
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
        if (!await ManagedGardenIds().ContainsAsync(gardenId, cancellationToken)) return Forbid();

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
        var device = await _dbContext.Devices
            .FirstOrDefaultAsync(d => d.Id == id && !d.IsDeleted && !d.Garden.IsDeleted);

        if (device == null) return NotFound();
        if (User.IsInRole("FarmManager") && !await ManagedGardenIds().ContainsAsync(device.GardenId)) return Forbid();
        return Ok(ToResponse(device));
    }

    [HttpPost]
    [Authorize(Roles = "SystemAdmin,FarmManager")]
    public async Task<IActionResult> Create([FromBody] DeviceMutationRequest request)
    {
        var farmManager = User.IsInRole("FarmManager");
        if (string.IsNullOrWhiteSpace(request.DeviceCode))
            return BadRequest(new { message = "Vui lòng nhập mã thiết bị." });

        var gardenId = farmManager && request.GardenId == 0 ? AssignedGardenId() ?? 0 : request.GardenId;
        if (farmManager && !await ManagedGardenIds().ContainsAsync(gardenId)) return Forbid();
        var code = farmManager ? request.DeviceCode.ToUpperInvariant() : request.DeviceCode;
        var error = await ValidateLocationAsync(gardenId, request.ParcelId);
        if (error != null) return error;
        if (await _dbContext.Devices.AnyAsync(d => d.DeviceCode == code))
            return Conflict(new { message = $"Mã thiết bị '{code}' đã tồn tại trong hệ thống (kể cả thiết bị đã xóa). Vui lòng chọn mã khác." });
        if (!farmManager && request.Status is "Active" or "Inactive" or "Maintenance")
            return BadRequest(new { message = "Choose Pending or Disabled when registering a device." });

        // Mobile sends Active when registering. Telemetry establishes the actual connection state.
        var status = request.Status is null or "Active" ? "Pending" : request.Status;
        var device = new Device
        {
            DeviceCode = code, DeviceType = string.IsNullOrWhiteSpace(request.DeviceType) ? "SensorNode" : request.DeviceType.Trim(),
            GardenId = gardenId, ParcelId = request.ParcelId, InstallDate = request.InstallDate,
            Description = request.Description?.Trim(), FirmwareVersion = request.FirmwareVersion?.Trim(), Status = status,
            CreatedAt = DateTime.UtcNow, CreatedBy = User.Identity?.Name
        };
        _dbContext.Devices.Add(device);
        ApiAudit.Add(_dbContext, HttpContext, "CREATE", $"Đăng ký thiết bị {device.DeviceCode}; vườn #{device.GardenId} qua API.");
        try
        {
            await _dbContext.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return Conflict(new { message = $"Mã thiết bị '{code}' đã tồn tại trong hệ thống. Vui lòng chọn mã khác." });
        }
        return CreatedAtAction(nameof(GetById), new { id = device.Id }, ToResponse(device));
    }

    [HttpPut("{id}")]
    [Authorize(Roles = "SystemAdmin,FarmManager")]
    public async Task<IActionResult> Update(int id, [FromBody] DeviceMutationRequest request)
    {
        var existing = await _dbContext.Devices.FirstOrDefaultAsync(d => d.Id == id && !d.IsDeleted && !d.Garden.IsDeleted);
        if (existing == null) return NotFound();
        var farmManager = User.IsInRole("FarmManager");
        var gardenId = farmManager && request.GardenId == 0 ? existing.GardenId : request.GardenId;
        if (farmManager)
        {
            var gardens = ManagedGardenIds();
            if (!await gardens.ContainsAsync(existing.GardenId) || !await gardens.ContainsAsync(gardenId)) return Forbid();
        }
        if (!farmManager && string.IsNullOrWhiteSpace(request.DeviceCode))
            return BadRequest(new { message = "Vui lòng nhập mã thiết bị." });
        if (!string.IsNullOrWhiteSpace(request.DeviceCode) &&
            !string.Equals(existing.DeviceCode, request.DeviceCode, farmManager ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            return BadRequest(new { message = "Device code cannot be changed after registration." });
        if (existing.ParcelId.HasValue && existing.GardenId != gardenId)
            return BadRequest(new { message = "Detach the device from its parcel before changing garden." });
        var parcelId = farmManager ? request.ParcelId : request.ParcelId ?? existing.ParcelId;
        var error = await ValidateLocationAsync(gardenId, parcelId);
        if (error != null) return error;
        if (!farmManager && request.Status is "Inactive" or "Maintenance")
            return BadRequest(new { message = "Invalid device status." });
        if (request.Status == "Active" && existing.Status != "Active")
            return BadRequest(new { message = "Connection status must be established by telemetry." });
        if (!string.IsNullOrWhiteSpace(request.DeviceType)) existing.DeviceType = request.DeviceType.Trim();
        existing.GardenId = gardenId;
        existing.ParcelId = parcelId;
        existing.InstallDate = request.InstallDate ?? existing.InstallDate;
        existing.Status = request.Status ?? existing.Status;
        if (!farmManager || request.FirmwareVersion != null) existing.FirmwareVersion = request.FirmwareVersion?.Trim();
        if (!farmManager || request.Description != null) existing.Description = request.Description?.Trim();
        existing.UpdatedAt = DateTime.UtcNow;
        existing.UpdatedBy = User.Identity?.Name;
        ApiAudit.Add(_dbContext, HttpContext, "UPDATE", $"Cập nhật thiết bị {existing.DeviceCode}; vườn #{existing.GardenId} qua API.");
        await _dbContext.SaveChangesAsync();
        return Ok(ToResponse(existing));
    }

    [HttpDelete("{id}")]
    [Authorize(Roles = "SystemAdmin,FarmManager")]
    public async Task<IActionResult> Delete(int id)
    {
        var device = await _dbContext.Devices.FirstOrDefaultAsync(d => d.Id == id && !d.IsDeleted && !d.Garden.IsDeleted);
        if (device == null) return NotFound();
        if (User.IsInRole("FarmManager") && !await ManagedGardenIds().ContainsAsync(device.GardenId)) return Forbid();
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

    private int? AssignedGardenId() =>
        int.TryParse(User.FindFirstValue("garden_id"), out var id) ? id : null;

    private IQueryable<int> ManagedGardenIds()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var assignedGardenId = AssignedGardenId();
        return _dbContext.Gardens.Where(g => !g.IsDeleted &&
            (g.Id == assignedGardenId || (userId != null && g.CreatedBy == userId))).Select(g => g.Id);
    }

    private async Task<IActionResult?> ValidateLocationAsync(int gardenId, int? parcelId)
    {
        if (!await _dbContext.Gardens.AnyAsync(g => g.Id == gardenId && !g.IsDeleted))
            return UnprocessableEntity(new { message = "Garden does not exist or is deleted." });
        if (parcelId.HasValue && !await _dbContext.Parcels.AnyAsync(p => p.Id == parcelId && p.GardenId == gardenId && !p.IsDeleted))
            return BadRequest(new { message = "Lô được chọn không thuộc vườn quản lý." });
        return null;
    }
}
