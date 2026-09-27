using System.Security.Claims;
using IGMS.Application.DTOs;
using IGMS.Domain.Entities;
using IGMS.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IGMS.WebApi.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "FarmManager")]
public class ParcelsController : ControllerBase
{
    private readonly IGMSDbContext _db;

    public ParcelsController(IGMSDbContext db) => _db = db;

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ParcelResponseDto>>> GetAll(CancellationToken cancellationToken)
    {
        var managedGardenIds = GetManagedGardens().Select(g => g.Id);

        var parcels = await _db.Parcels.AsNoTracking()
            .Where(p => !p.IsDeleted && managedGardenIds.Contains(p.GardenId))
            .Include(p => p.Garden)
            .Include(p => p.Devices.Where(d => !d.IsDeleted))
            .OrderBy(p => p.Name)
            .ToListAsync(cancellationToken);

        return Ok(parcels.Select(ToResponse).ToList());
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ParcelResponseDto>> GetById(int id, CancellationToken cancellationToken)
    {
        var managedGardenIds = GetManagedGardens().Select(g => g.Id);

        var parcel = await _db.Parcels.AsNoTracking()
            .Include(p => p.Garden)
            .Include(p => p.Devices.Where(d => !d.IsDeleted))
            .FirstOrDefaultAsync(p => p.Id == id && managedGardenIds.Contains(p.GardenId) && !p.IsDeleted, cancellationToken);
        return parcel == null ? NotFound() : Ok(ToResponse(parcel));
    }

    [HttpPost]
    public async Task<ActionResult<ParcelResponseDto>> Create(ParcelUpsertDto request, CancellationToken cancellationToken)
    {
        var gardenId = request.GardenId;
        var gardenIsManaged = await GetManagedGardens().AnyAsync(g => g.Id == gardenId, cancellationToken);
        if (!gardenIsManaged) return Forbid();

        var gardenExists = await _db.Gardens.AnyAsync(g => g.Id == gardenId && !g.IsDeleted, cancellationToken);
        if (!gardenExists) return UnprocessableEntity(new { message = "Vườn được phân công không tồn tại hoặc đã ngừng hoạt động." });

        var parcel = new Parcel
        {
            GardenId = gardenId,
            Name = request.Name.Trim(),
            AreaSquareMeters = request.AreaSquareMeters,
            PlantCount = request.PlantCount,
            SoilType = Clean(request.SoilType),
            Description = Clean(request.Description),
            IrrigationThreshold = request.IrrigationThreshold,
            CultivationStatus = request.CultivationStatus,
            CreatedAt = DateTime.UtcNow,
            CreatedBy = User.FindFirstValue(ClaimTypes.NameIdentifier)
        };

        var devices = await GetAssignableDevicesAsync(request.DeviceIds, gardenId, null, cancellationToken);
        if (devices == null) return UnprocessableEntity(new { message = "Chỉ có thể gán thiết bị đang hoạt động, chưa thuộc lô khác và cùng vùng trồng." });
        var selectedDeviceIds = devices.Select(d => d.Id).ToHashSet();
        var configurations = request.DeviceConfigurations ?? new List<ParcelDeviceConfigurationDto>();
        if (configurations.Any(c => !selectedDeviceIds.Contains(c.Id)))
            return BadRequest(new { message = "Không thể chỉnh cấu hình thiết bị chưa được chọn cho lô này." });
        if (request.AddNewDevice && !ValidNewDevice(request.NewDevice))
            return BadRequest(new { message = "Hãy nhập mã thiết bị và loại thiết bị mới." });
        if (request.AddNewDevice && await _db.Devices.AnyAsync(d => d.DeviceCode == request.NewDevice.DeviceCode!.Trim(), cancellationToken))
            return Conflict(new { message = "Mã thiết bị này đã được đăng ký." });

        _db.Parcels.Add(parcel);
        foreach (var device in devices) device.Parcel = parcel;
        foreach (var config in configurations)
        {
            var device = devices.First(d => d.Id == config.Id);
            device.DeviceType = Clean(config.DeviceType);
            device.InstallDate = config.InstallDate;
            device.Description = Clean(config.Description);
            device.UpdatedAt = DateTime.UtcNow;
        }
        if (request.AddNewDevice) parcel.Devices.Add(CreateDevice(request.NewDevice, gardenId, parcel));
        await _db.SaveChangesAsync(cancellationToken);
        await _db.Entry(parcel).Reference(p => p.Garden).LoadAsync(cancellationToken);
        await _db.Entry(parcel).Collection(p => p.Devices).LoadAsync(cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = parcel.Id }, ToResponse(parcel));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<ParcelResponseDto>> Update(int id, ParcelUpsertDto request, CancellationToken cancellationToken)
    {
        var gardenId = request.GardenId;
        var managedGardenIds = GetManagedGardens().Select(g => g.Id);
        if (!await GetManagedGardens().AnyAsync(g => g.Id == gardenId, cancellationToken)) return Forbid();

        var parcel = await _db.Parcels.Include(p => p.Garden).Include(p => p.Devices)
            .FirstOrDefaultAsync(p => p.Id == id && managedGardenIds.Contains(p.GardenId) && !p.IsDeleted, cancellationToken);
        if (parcel == null) return NotFound();

        var devices = await GetAssignableDevicesAsync(request.DeviceIds, gardenId, id, cancellationToken);
        if (devices == null) return UnprocessableEntity(new { message = "Chỉ có thể gán thiết bị đang hoạt động, chưa thuộc lô khác và cùng vùng trồng." });
        if (request.AddNewDevice && !ValidNewDevice(request.NewDevice))
            return BadRequest(new { message = "Hãy nhập mã thiết bị và loại thiết bị mới." });
        if (request.AddNewDevice && await _db.Devices.AnyAsync(d => d.DeviceCode == request.NewDevice.DeviceCode!.Trim(), cancellationToken))
            return Conflict(new { message = "Mã thiết bị này đã được đăng ký." });

        var deviceIds = devices.Select(d => d.Id).ToHashSet();
        var configurations = request.DeviceConfigurations ?? new List<ParcelDeviceConfigurationDto>();
        if (configurations.Any(c => !deviceIds.Contains(c.Id) && parcel.Devices.All(d => d.Id != c.Id)))
            return BadRequest(new { message = "Không thể chỉnh cấu hình thiết bị không được gắn vào lô này." });

        parcel.Name = request.Name.Trim();
        parcel.AreaSquareMeters = request.AreaSquareMeters;
        parcel.PlantCount = request.PlantCount;
        parcel.SoilType = Clean(request.SoilType);
        parcel.Description = Clean(request.Description);
        parcel.IrrigationThreshold = request.IrrigationThreshold;
        parcel.CultivationStatus = request.CultivationStatus;
        foreach (var existingDevice in parcel.Devices) existingDevice.ParcelId = null;
        foreach (var device in devices) device.ParcelId = id;
        foreach (var config in configurations.Where(c => deviceIds.Contains(c.Id)))
        {
            var device = devices.First(d => d.Id == config.Id);
            device.DeviceType = Clean(config.DeviceType);
            device.InstallDate = config.InstallDate;
            device.Description = Clean(config.Description);
            device.UpdatedAt = DateTime.UtcNow;
        }
        if (request.AddNewDevice) parcel.Devices.Add(CreateDevice(request.NewDevice, gardenId, parcel));
        parcel.UpdatedAt = DateTime.UtcNow;
        parcel.UpdatedBy = User.FindFirstValue(ClaimTypes.NameIdentifier);
        await _db.SaveChangesAsync(cancellationToken);
        return Ok(ToResponse(parcel));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var managedGardenIds = GetManagedGardens().Select(g => g.Id);
        var parcel = await _db.Parcels.Include(p => p.Devices).FirstOrDefaultAsync(
            p => p.Id == id && managedGardenIds.Contains(p.GardenId) && !p.IsDeleted, cancellationToken);
        if (parcel == null) return NotFound();

        parcel.IsDeleted = true;
        foreach (var device in parcel.Devices) device.ParcelId = null;
        parcel.UpdatedAt = DateTime.UtcNow;
        parcel.UpdatedBy = User.FindFirstValue(ClaimTypes.NameIdentifier);
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private IQueryable<Garden> GetManagedGardens()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var assignedGardenId = int.TryParse(User.FindFirstValue("garden_id"), out var id) ? id : (int?)null;
        return _db.Gardens.Where(g => !g.IsDeleted &&
            ((userId != null && g.CreatedBy == userId) ||
             (assignedGardenId.HasValue && g.Id == assignedGardenId.Value)));
    }

    private async Task<List<Device>?> GetAssignableDevicesAsync(
        IEnumerable<int>? requestedIds, int gardenId, int? currentParcelId, CancellationToken cancellationToken)
    {
        var ids = (requestedIds ?? Enumerable.Empty<int>()).Distinct().ToList();
        if (ids.Count == 0) return new List<Device>();

        var devices = await _db.Devices
            .Where(d => ids.Contains(d.Id) && d.GardenId == gardenId && !d.IsDeleted &&
                        (d.ParcelId == null || d.ParcelId == currentParcelId))
            .ToListAsync(cancellationToken);
        return devices.Count == ids.Count ? devices : null;
    }

    private static bool ValidNewDevice(ParcelDeviceDraftDto? draft) =>
        !string.IsNullOrWhiteSpace(draft?.DeviceCode) && draft.DeviceCode.Trim().Length <= 100 &&
        !string.IsNullOrWhiteSpace(draft.DeviceType) && draft.DeviceType.Trim().Length <= 100 &&
        (draft.Description?.Length ?? 0) <= 1000;

    private Device CreateDevice(ParcelDeviceDraftDto draft, int gardenId, Parcel parcel) => new()
    {
        GardenId = gardenId,
        Parcel = parcel,
        DeviceCode = draft.DeviceCode!.Trim(),
        DeviceType = draft.DeviceType!.Trim(),
        Status = "Pending",
        InstallDate = draft.InstallDate,
        Description = Clean(draft.Description),
        CreatedAt = DateTime.UtcNow,
        CreatedBy = User.FindFirstValue(ClaimTypes.NameIdentifier)
    };

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static ParcelResponseDto ToResponse(Parcel p) => new()
    {
        Id = p.Id,
        GardenId = p.GardenId,
        GardenName = p.Garden.Name,
        GardenLocation = p.Garden.Location,
        GardenElevationMeters = p.Garden.ElevationMeters,
        Name = p.Name,
        AreaSquareMeters = p.AreaSquareMeters,
        PlantCount = p.PlantCount,
        SoilType = p.SoilType,
        Description = p.Description,
        IrrigationThreshold = p.IrrigationThreshold,
        CultivationStatus = p.CultivationStatus,
        Devices = p.Devices.Where(d => !d.IsDeleted).Select(d => new ParcelDeviceDto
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
        }).ToList()
    };
}
