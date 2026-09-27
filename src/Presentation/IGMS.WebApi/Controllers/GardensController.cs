using IGMS.Domain.Entities;
using IGMS.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IGMS.WebApi.Controllers;

/// <summary>
/// CRUD controller for Garden management.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "SystemAdmin,FarmManager")]
public class GardensController : ControllerBase
{
    private readonly IGMSDbContext _dbContext;

    public GardensController(IGMSDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var gardens = await _dbContext.Gardens.ToListAsync();
        return Ok(gardens);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(int id)
    {
        var garden = await _dbContext.Gardens
            .Include(g => g.Devices)
            .Include(g => g.Parcels)
            .FirstOrDefaultAsync(g => g.Id == id);

        if (garden == null) return NotFound();
        return Ok(garden);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] Garden garden)
    {
        garden.CreatedAt = DateTime.UtcNow;
        _dbContext.Gardens.Add(garden);
        await _dbContext.SaveChangesAsync();
        return CreatedAtAction(nameof(GetById), new { id = garden.Id }, garden);
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> Update(int id, [FromBody] Garden garden)
    {
        var existing = await _dbContext.Gardens.FindAsync(id);
        if (existing == null) return NotFound();

        existing.Name = garden.Name;
        existing.Location = garden.Location;
        existing.Latitude = garden.Latitude;
        existing.Longitude = garden.Longitude;
        existing.ElevationMeters = garden.ElevationMeters;
        existing.Description = garden.Description;
        existing.UpdatedAt = DateTime.UtcNow;

        await _dbContext.SaveChangesAsync();
        return Ok(existing);
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(int id)
    {
        var garden = await _dbContext.Gardens.FindAsync(id);
        if (garden == null) return NotFound();

        garden.IsDeleted = true;
        garden.UpdatedAt = DateTime.UtcNow;
        await _dbContext.SaveChangesAsync();
        return NoContent();
    }
}
