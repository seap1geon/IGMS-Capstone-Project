using IGMS.Domain.Entities;
using IGMS.Application.DTOs;
using IGMS.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IGMS.WebApi.Controllers;

public class DeviceUpsertDto
{
    public int GardenId { get; set; }
    public int? ParcelId { get; set; }
    public string DeviceCode { get; set; } = string.Empty;
    public string? DeviceType { get; set; }
    public string Status { get; set; } = "Active";
    public DateTime? InstallDate { get; set; }
    public string? FirmwareVersion { get; set; }
    public string? Description { get; set; }
}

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
    [Authorize(Roles = "SystemAdmin,FarmManager")]
    public async Task<IActionResult> Create([FromBody] DeviceUpsertDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.DeviceCode))
            return BadRequest("Mã thiết bị không được để trống.");

        if (User.IsInRole("FarmManager"))
        {
            var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            var assignedGardenId = int.TryParse(User.FindFirst("garden_id")?.Value, out var parsed) ? parsed : (int?)null;
            if (dto.GardenId <= 0 && assignedGardenId.HasValue) dto.GardenId = assignedGardenId.Value;
            var canAccessGarden = await _dbContext.Gardens.AnyAsync(g => g.Id == dto.GardenId && !g.IsDeleted &&
                ((assignedGardenId.HasValue && assignedGardenId.Value == g.Id) || (userId != null && g.CreatedBy == userId)));
            if (!canAccessGarden) return Forbid();
            if (dto.ParcelId.HasValue && !await _dbContext.Parcels.AnyAsync(p => p.Id == dto.ParcelId && p.GardenId == dto.GardenId && !p.IsDeleted))
                return BadRequest("Lô được chọn không thuộc vườn quản lý.");
        }

        if (dto.GardenId <= 0)
            return BadRequest("Vui lòng chọn Vườn sâm hợp lệ.");

        var exists = await _dbContext.Devices.AnyAsync(d => d.DeviceCode == dto.DeviceCode && !d.IsDeleted);
        if (exists)
            return BadRequest($"Mã thiết bị '{dto.DeviceCode}' đã tồn tại trong hệ thống.");

        var device = new Device
        {
            GardenId = dto.GardenId,
            ParcelId = dto.ParcelId,
            DeviceCode = dto.DeviceCode.Trim().ToUpperInvariant(),
            DeviceType = string.IsNullOrWhiteSpace(dto.DeviceType) ? "SensorNode" : dto.DeviceType,
            Status = string.IsNullOrWhiteSpace(dto.Status) ? "Active" : dto.Status,
            FirmwareVersion = dto.FirmwareVersion ?? "v1.2.4-esp32",
            Description = dto.Description,
            CreatedAt = DateTime.UtcNow
        };

        _dbContext.Devices.Add(device);
        await _dbContext.SaveChangesAsync();
        return CreatedAtAction(nameof(GetById), new { id = device.Id }, device);
    }

    [HttpPut("{id}")]
    [Authorize(Roles = "SystemAdmin,FarmManager")]
    public async Task<IActionResult> Update(int id, [FromBody] DeviceUpsertDto dto)
    {
        var existing = await _dbContext.Devices.FindAsync(id);
        if (existing == null) return NotFound("Không tìm thấy thiết bị cần cập nhật.");

        if (User.IsInRole("FarmManager"))
        {
            var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            var assignedGardenId = int.TryParse(User.FindFirst("garden_id")?.Value, out var parsed) ? parsed : (int?)null;
            var canAccessCurrentGarden = await _dbContext.Gardens.AnyAsync(g => g.Id == existing.GardenId && !g.IsDeleted &&
                ((assignedGardenId.HasValue && assignedGardenId.Value == g.Id) || (userId != null && g.CreatedBy == userId)));
            if (!canAccessCurrentGarden) return Forbid();
            var targetGardenId = dto.GardenId > 0 ? dto.GardenId : existing.GardenId;
            var canAccessTargetGarden = await _dbContext.Gardens.AnyAsync(g => g.Id == targetGardenId && !g.IsDeleted &&
                ((assignedGardenId.HasValue && assignedGardenId.Value == g.Id) || (userId != null && g.CreatedBy == userId)));
            if (!canAccessTargetGarden) return Forbid();
            if (dto.ParcelId.HasValue && !await _dbContext.Parcels.AnyAsync(p => p.Id == dto.ParcelId && p.GardenId == targetGardenId && !p.IsDeleted))
                return BadRequest("Lô được chọn không thuộc vườn quản lý.");
        }

        if (!string.IsNullOrWhiteSpace(dto.DeviceCode))
            existing.DeviceCode = dto.DeviceCode.Trim().ToUpperInvariant();

        if (!string.IsNullOrWhiteSpace(dto.DeviceType))
            existing.DeviceType = dto.DeviceType;

        if (!string.IsNullOrWhiteSpace(dto.Status))
            existing.Status = dto.Status;

        if (dto.GardenId > 0)
            existing.GardenId = dto.GardenId;

        existing.ParcelId = dto.ParcelId;
        existing.FirmwareVersion = dto.FirmwareVersion ?? existing.FirmwareVersion;
        existing.Description = dto.Description ?? existing.Description;
        existing.UpdatedAt = DateTime.UtcNow;

        await _dbContext.SaveChangesAsync();
        return Ok(existing);
    }

    [HttpDelete("{id}")]
    [Authorize(Roles = "SystemAdmin,FarmManager")]
    public async Task<IActionResult> Delete(int id)
    {
        var device = await _dbContext.Devices.FindAsync(id);
        if (device == null) return NotFound("Không tìm thấy thiết bị cần xóa.");

        if (User.IsInRole("FarmManager"))
        {
            var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            var assignedGardenId = int.TryParse(User.FindFirst("garden_id")?.Value, out var parsed) ? parsed : (int?)null;
            var canAccessGarden = await _dbContext.Gardens.AnyAsync(g => g.Id == device.GardenId && !g.IsDeleted &&
                ((assignedGardenId.HasValue && assignedGardenId.Value == g.Id) || (userId != null && g.CreatedBy == userId)));
            if (!canAccessGarden) return Forbid();
        }

        device.IsDeleted = true;
        device.UpdatedAt = DateTime.UtcNow;
        await _dbContext.SaveChangesAsync();
        return NoContent();
    }
}
