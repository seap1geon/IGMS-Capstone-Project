using System.Security.Claims;
using IGMS.WebApi.Services;
using IGMS.Application.DTOs;
using IGMS.Domain.Entities;
using IGMS.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IGMS.WebApi.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "SystemAdmin,FarmManager")]
public class GardensController : ControllerBase
{
    private readonly IGMSDbContext _dbContext;

    public GardensController(IGMSDbContext dbContext) => _dbContext = dbContext;

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<GardenResponseDto>>> GetAll(CancellationToken cancellationToken)
    {
        var query = User.IsInRole("SystemAdmin")
            ? _dbContext.Gardens.Where(g => !g.IsDeleted)
            : GetManagedGardens();

        var gardens = await query.AsNoTracking()
            .Include(g => g.Parcels)
            .OrderBy(g => g.Name)
            .ToListAsync(cancellationToken);
        return Ok(gardens.Select(ToResponse).ToList());
    }

    [HttpGet("assigned")]
    [Authorize(Roles = "FarmManager")]
    public async Task<ActionResult<IReadOnlyList<GardenSummaryDto>>> GetAssigned(CancellationToken cancellationToken)
    {
        var gardens = await GetManagedGardens().AsNoTracking()
            .OrderBy(g => g.Name)
            .Select(g => new GardenSummaryDto
            {
                Id = g.Id,
                Name = g.Name,
                Location = g.Location,
                ElevationMeters = g.ElevationMeters
            })
            .ToListAsync(cancellationToken);
        return Ok(gardens);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<GardenResponseDto>> GetById(int id, CancellationToken cancellationToken)
    {
        var query = User.IsInRole("SystemAdmin") ? _dbContext.Gardens : GetManagedGardens();
        var garden = await query.AsNoTracking()
            .Include(g => g.Parcels)
            .FirstOrDefaultAsync(g => g.Id == id && !g.IsDeleted, cancellationToken);
        return garden == null ? NotFound() : Ok(ToResponse(garden));
    }

    [HttpPost]
    public async Task<ActionResult<GardenResponseDto>> Create(GardenUpsertDto request, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var name = EntityNameRules.Normalize(request.Name);
        if (await GardenNameTakenAsync(name, null, cancellationToken))
            return Conflict(new { message = EntityNameRules.GardenDuplicateMessage(name) });

        var garden = new Garden
        {
            Name = name,
            Location = Clean(request.Location),
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            ElevationMeters = request.ElevationMeters,
            Description = Clean(request.Description),
            MediaPath = Clean(request.MediaPath),
            CreatedAt = DateTime.UtcNow,
            CreatedBy = userId
        };

        if (User.IsInRole("FarmManager") && userId != null)
        {
            // The creator manages the garden through a normal assignment, so an admin can revoke it later.
            garden.ManagerAssignments.Add(new GardenManagerAssignment
            {
                ManagerUserId = userId,
                Source = GardenManagerAssignment.SourceCreated,
                AssignedByUserId = userId,
                StartedAt = DateTime.UtcNow
            });

            foreach (var draft in request.InitialParcels?.Where(p => !string.IsNullOrWhiteSpace(p.Name)) ?? Enumerable.Empty<InitialParcelDto>())
            {
                garden.Parcels.Add(new Parcel
                {
                    Name = EntityNameRules.Normalize(draft.Name),
                    AreaSquareMeters = draft.AreaSquareMeters,
                    SoilType = Clean(draft.SoilType),
                    Description = Clean(draft.Description),
                    IrrigationThreshold = draft.IrrigationThreshold,
                    CultivationStatus = "Growing",
                    CreatedAt = DateTime.UtcNow,
                    CreatedBy = userId
                });
            }
        }

        _dbContext.Gardens.Add(garden);
        ApiAudit.Add(_dbContext, HttpContext, "CREATE", $"Tạo vườn {garden.Name} qua API.");
        await _dbContext.SaveChangesAsync(cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = garden.Id }, ToResponse(garden));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<GardenResponseDto>> Update(int id, GardenUpsertDto request, CancellationToken cancellationToken)
    {
        var query = User.IsInRole("SystemAdmin") ? _dbContext.Gardens : GetManagedGardens();
        var garden = await query.Include(g => g.Parcels)
            .FirstOrDefaultAsync(g => g.Id == id && !g.IsDeleted, cancellationToken);
        if (garden == null) return NotFound();

        var name = EntityNameRules.Normalize(request.Name);
        // Chỉ kiểm tra trùng khi đổi tên, để vườn cũ (đã trùng tên từ trước) vẫn sửa được các thông tin khác.
        if (!string.Equals(name, EntityNameRules.Normalize(garden.Name), StringComparison.OrdinalIgnoreCase)
            && await GardenNameTakenAsync(name, garden.Id, cancellationToken))
            return Conflict(new { message = EntityNameRules.GardenDuplicateMessage(name) });

        garden.Name = name;
        garden.Location = Clean(request.Location);
        garden.Latitude = request.Latitude;
        garden.Longitude = request.Longitude;
        garden.ElevationMeters = request.ElevationMeters;
        garden.Description = Clean(request.Description);
        garden.MediaPath = Clean(request.MediaPath);
        garden.UpdatedAt = DateTime.UtcNow;
        garden.UpdatedBy = User.FindFirstValue(ClaimTypes.NameIdentifier);
        ApiAudit.Add(_dbContext, HttpContext, "UPDATE", $"Cập nhật vườn #{garden.Id} qua API.");
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ToResponse(garden));
    }

    /// <summary>Tên vườn đã có trong hệ thống (không phân biệt hoa thường, bỏ vườn đã xóa và chính vườn đang sửa).</summary>
    private Task<bool> GardenNameTakenAsync(string name, int? exceptId, CancellationToken cancellationToken)
    {
        var lowered = name.ToLower();
        return _dbContext.Gardens.AnyAsync(g => !g.IsDeleted && g.Id != exceptId && g.Name.Trim().ToLower() == lowered, cancellationToken);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var query = User.IsInRole("SystemAdmin") ? _dbContext.Gardens : GetManagedGardens();
        var garden = await query.Include(g => g.Parcels)
            .Include(g => g.Devices)
            .FirstOrDefaultAsync(g => g.Id == id && !g.IsDeleted, cancellationToken);
        if (garden == null) return NotFound();

        var now = DateTime.UtcNow;
        garden.IsDeleted = true;
        garden.UpdatedAt = now;
        garden.UpdatedBy = User.FindFirstValue(ClaimTypes.NameIdentifier);
        foreach (var parcel in garden.Parcels.Where(p => !p.IsDeleted))
        {
            parcel.IsDeleted = true;
            parcel.UpdatedAt = now;
            parcel.UpdatedBy = garden.UpdatedBy;
        }
        foreach (var device in garden.Devices.Where(d => !d.IsDeleted))
        {
            device.IsDeleted = true;
            device.UpdatedAt = now;
            device.UpdatedBy = garden.UpdatedBy;
        }

        ApiAudit.Add(_dbContext, HttpContext, "DELETE", $"Xóa vườn #{garden.Id} và lô/thiết bị trực thuộc qua API.");
        await _dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private IQueryable<Garden> GetManagedGardens() => _dbContext.ManagedGardens(User.FindFirstValue(ClaimTypes.NameIdentifier));

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static GardenResponseDto ToResponse(Garden garden) => new()
    {
        Id = garden.Id,
        Name = garden.Name,
        Location = garden.Location,
        Latitude = garden.Latitude,
        Longitude = garden.Longitude,
        ElevationMeters = garden.ElevationMeters,
        Description = garden.Description,
        MediaPath = garden.MediaPath,
        ParcelCount = garden.Parcels.Count(p => !p.IsDeleted),
        TotalParcelAreaSquareMeters = garden.Parcels.Where(p => !p.IsDeleted).Sum(p => p.AreaSquareMeters ?? 0)
    };
}
