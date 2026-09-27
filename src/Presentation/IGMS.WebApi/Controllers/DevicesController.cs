using IGMS.Domain.Entities;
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
    public async Task<IActionResult> GetAll([FromQuery] int? gardenId)
    {
        var query = _dbContext.Devices.AsQueryable();

        if (gardenId.HasValue)
            query = query.Where(d => d.GardenId == gardenId.Value);

        var devices = await query.ToListAsync();
        return Ok(devices);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(int id)
    {
        var device = await _dbContext.Devices
            .Include(d => d.Garden)
            .FirstOrDefaultAsync(d => d.Id == id);

        if (device == null) return NotFound();
        return Ok(device);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] Device device)
    {
        device.CreatedAt = DateTime.UtcNow;
        _dbContext.Devices.Add(device);
        await _dbContext.SaveChangesAsync();
        return CreatedAtAction(nameof(GetById), new { id = device.Id }, device);
    }

    [HttpPut("{id}")]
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
