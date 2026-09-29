using IGMS.Domain.Entities;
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
        var query = _dbContext.Devices.AsQueryable();

        if (User.IsInRole("FarmManager"))
        {
            if (!int.TryParse(User.FindFirst("garden_id")?.Value, out var assignedGardenId)) return Forbid();
            if (gardenId.HasValue && gardenId.Value != assignedGardenId) return Forbid();
            query = query.Where(d => d.GardenId == assignedGardenId && !d.IsDeleted);
        }

        if (gardenId.HasValue)
            query = query.Where(d => d.GardenId == gardenId.Value);

        var devices = await query.ToListAsync();
        return Ok(devices);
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
            .Include(d => d.Garden)
            .FirstOrDefaultAsync(d => d.Id == id);

        if (device == null) return NotFound();
        return Ok(device);
    }

    [HttpPost]
    [Authorize(Roles = "SystemAdmin")]
    public async Task<IActionResult> Create([FromBody] Device device)
    {
        device.CreatedAt = DateTime.UtcNow;
        _dbContext.Devices.Add(device);
        await _dbContext.SaveChangesAsync();
        return CreatedAtAction(nameof(GetById), new { id = device.Id }, device);
    }

    [HttpPut("{id}")]
    [Authorize(Roles = "SystemAdmin")]
    public async Task<IActionResult> Update(int id, [FromBody] Device device)
    {
        var existing = await _dbContext.Devices.FindAsync(id);
        if (existing == null) return NotFound();

        existing.DeviceCode = device.DeviceCode;
        existing.DeviceType = device.DeviceType;
        existing.Status = device.Status;
        existing.FirmwareVersion = device.FirmwareVersion;
        existing.Description = device.Description;
        existing.UpdatedAt = DateTime.UtcNow;

        await _dbContext.SaveChangesAsync();
        return Ok(existing);
    }

    [HttpDelete("{id}")]
    [Authorize(Roles = "SystemAdmin")]
    public async Task<IActionResult> Delete(int id)
    {
        var device = await _dbContext.Devices.FindAsync(id);
        if (device == null) return NotFound();

        device.IsDeleted = true;
        device.UpdatedAt = DateTime.UtcNow;
        await _dbContext.SaveChangesAsync();
        return NoContent();
    }
}
