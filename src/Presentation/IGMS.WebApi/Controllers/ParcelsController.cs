using IGMS.WebApi.Services;
using Microsoft.Data.SqlClient;
using System.Security.Claims;
using IGMS.Application.DTOs;
using IGMS.Domain.Entities;
using IGMS.Infrastructure.Services;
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
    private readonly NotificationUpdates? _notificationUpdates;

    public ParcelsController(IGMSDbContext db, NotificationUpdates? notificationUpdates = null)
    {
        _db = db;
        _notificationUpdates = notificationUpdates;
    }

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

        var result = parcels.Select(ToResponse).ToList();
        await PopulateAssignmentsAsync(result, cancellationToken);
        return Ok(result);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ParcelResponseDto>> GetById(int id, CancellationToken cancellationToken)
    {
        var managedGardenIds = GetManagedGardens().Select(g => g.Id);

        var parcel = await _db.Parcels.AsNoTracking()
            .Include(p => p.Garden)
            .Include(p => p.Devices.Where(d => !d.IsDeleted))
            .FirstOrDefaultAsync(p => p.Id == id && managedGardenIds.Contains(p.GardenId) && !p.IsDeleted, cancellationToken);
        if (parcel == null) return NotFound();
        var result = ToResponse(parcel);
        await PopulateAssignmentsAsync([result], cancellationToken);
        return Ok(result);
    }

    [HttpPost]
    public async Task<ActionResult<ParcelResponseDto>> Create(ParcelUpsertDto request, CancellationToken cancellationToken)
    {
        var gardenId = request.GardenId;
        var gardenIsManaged = await GetManagedGardens().AnyAsync(g => g.Id == gardenId, cancellationToken);
        if (!gardenIsManaged) return Forbid();

        var gardenExists = await _db.Gardens.AnyAsync(g => g.Id == gardenId && !g.IsDeleted, cancellationToken);
        if (!gardenExists) return UnprocessableEntity(new { message = "Vườn được phân công không tồn tại hoặc đã ngừng hoạt động." });

        var name = EntityNameRules.Normalize(request.Name);
        if (await ParcelNameTakenAsync(gardenId, name, null, cancellationToken))
            return Conflict(new { message = EntityNameRules.ParcelDuplicateMessage(name) });

        var parcel = new Parcel
        {
            GardenId = gardenId,
            Name = name,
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

        if (parcel.GardenId != gardenId)
            return BadRequest(new { message = "Chỉ có thể cập nhật lô và thiết bị trong cùng vườn." });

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

        var name = EntityNameRules.Normalize(request.Name);
        // Chỉ kiểm tra trùng khi đổi tên, để lô cũ (đã trùng tên từ trước) vẫn sửa được các thông tin khác.
        if (!string.Equals(name, EntityNameRules.Normalize(parcel.Name), StringComparison.OrdinalIgnoreCase)
            && await ParcelNameTakenAsync(gardenId, name, parcel.Id, cancellationToken))
            return Conflict(new { message = EntityNameRules.ParcelDuplicateMessage(name) });

        parcel.Name = name;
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
        var result = ToResponse(parcel);
        await PopulateAssignmentsAsync([result], cancellationToken);
        if (_notificationUpdates != null && result.FarmerAssignment?.FarmerId is { Length: > 0 } assignedFarmerId)
        {
            await _notificationUpdates.PublishScopeChangedAsync(
                [assignedFarmerId],
                "parcel_updated",
                $"Thông tin lô {parcel.Name} hoặc thiết bị gắn vào lô vừa được cập nhật.");
        }
        return Ok(result);
    }

    /// <summary>Tên lô đã có trong cùng vườn (không phân biệt hoa thường, bỏ lô đã xóa và chính lô đang sửa).</summary>
    private Task<bool> ParcelNameTakenAsync(int gardenId, string name, int? exceptId, CancellationToken cancellationToken)
    {
        var lowered = name.ToLower();
        return _db.Parcels.AnyAsync(p => p.GardenId == gardenId && !p.IsDeleted && p.Id != exceptId && p.Name.Trim().ToLower() == lowered, cancellationToken);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var managedGardenIds = GetManagedGardens().Select(g => g.Id);
        var parcel = await _db.Parcels.Include(p => p.Devices).FirstOrDefaultAsync(
            p => p.Id == id && managedGardenIds.Contains(p.GardenId) && !p.IsDeleted, cancellationToken);
        if (parcel == null) return NotFound();

        var assignment = await _db.ParcelAssignments.SingleOrDefaultAsync(a => a.ParcelId == id && a.EndedAt == null, cancellationToken);
        if (assignment != null)
        {
            assignment.EndedAt = DateTime.UtcNow;
            assignment.EndedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        }
        parcel.IsDeleted = true;
        foreach (var device in parcel.Devices) device.ParcelId = null;
        parcel.UpdatedAt = DateTime.UtcNow;
        parcel.UpdatedBy = User.FindFirstValue(ClaimTypes.NameIdentifier);
        await _db.SaveChangesAsync(cancellationToken);
        if (_notificationUpdates != null && assignment?.FarmerId is { Length: > 0 } deletedParcelFarmerId)
        {
            await _notificationUpdates.PublishScopeChangedAsync(
                [deletedParcelFarmerId],
                "parcel_deleted",
                $"Lô {parcel.Name} đã được gỡ khỏi danh sách canh tác.");
        }
        return NoContent();
    }

    [HttpGet("eligible-farmers")]
    public async Task<ActionResult<List<ParcelFarmerDto>>> EligibleFarmers(CancellationToken ct)
    {
        var gardens = GetManagedGardens().Select(g => g.Id);
        return Ok(await EligibleFarmersQuery().Where(u => gardens.Contains(u.AssignedGardenId!.Value))
            .OrderBy(u => u.FullName).ThenBy(u => u.Id)
            .Select(u => new ParcelFarmerDto(u.Id, u.FullName, u.AssignedGardenId!.Value)).ToListAsync(ct));
    }

    [HttpGet("{id:int}/farmer-assignments")]
    public async Task<ActionResult<List<ParcelAssignmentDto>>> AssignmentHistory(int id, CancellationToken ct)
    {
        if (!await ManagedParcels().AnyAsync(p => p.Id == id, ct)) return NotFound();
        var assignments = _db.ParcelAssignments.Where(a => a.ParcelId == id)
            .OrderByDescending(a => a.StartedAt).ThenByDescending(a => a.Id);
        return Ok((await AssignmentRows(assignments).ToListAsync(ct)).Select(row => row.Assignment).ToList());
    }

    [HttpPut("{id:int}/farmer-assignment")]
    public async Task<IActionResult> SetFarmer(int id, SetParcelFarmerRequest request, CancellationToken ct)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (actor is null) return Unauthorized();
        await using var transaction = await _db.Database.BeginTransactionAsync(ct);
        var parcel = await ManagedParcels().SingleOrDefaultAsync(p => p.Id == id, ct);
        if (parcel is null) return NotFound();
        var farmerId = Clean(request.FarmerId);
        if (farmerId != null && !await EligibleFarmersQuery().AnyAsync(u => u.Id == farmerId && u.AssignedGardenId == parcel.GardenId, ct))
            return UnprocessableEntity(new { message = "Chọn tài khoản Farmer đang hoạt động trong cùng vườn." });

        var current = await _db.ParcelAssignments.SingleOrDefaultAsync(a => a.ParcelId == id && a.EndedAt == null, ct);
        if (current?.Id != request.ExpectedAssignmentId)
            return Conflict(new { message = "Phân công đã thay đổi. Tải lại trang và thử lại." });
        if (current?.FarmerId == farmerId) return NoContent();

        var now = DateTime.UtcNow;
        try
        {
            if (current != null)
            {
                current.EndedAt = now;
                current.EndedByUserId = actor;
                await _db.SaveChangesAsync(ct);
            }
            if (farmerId != null)
                _db.ParcelAssignments.Add(new ParcelAssignment
                {
                    ParcelId = id, FarmerId = farmerId, AssignedByUserId = actor, StartedAt = now
                });
            ApiAudit.Add(_db, HttpContext, "ParcelAssignment",
                $"Lô #{id}: đổi Farmer từ {current?.FarmerId ?? "chưa giao"} sang {farmerId ?? "chưa giao"}.");
            await _db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            if (_notificationUpdates != null)
            {
                if (current?.FarmerId is { Length: > 0 } previousFarmerId)
                {
                    await _notificationUpdates.PublishScopeChangedAsync(
                        [previousFarmerId],
                        "parcel_revoked",
                        $"Phân công lô {parcel.Name} của bạn vừa được thu hồi.");
                }
                if (farmerId is { Length: > 0 })
                {
                    await _notificationUpdates.PublishScopeChangedAsync(
                        [farmerId],
                        "parcel_assigned",
                        $"Bạn vừa được phân công phụ trách lô {parcel.Name}.");
                }
            }
            return NoContent();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new { message = "Phân công đã thay đổi. Tải lại trang và thử lại." });
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return Conflict(new { message = "Lô vừa được phân công. Tải lại trang và thử lại." });
        }
    }

    private IQueryable<Garden> GetManagedGardens() => _db.ManagedGardens(User.FindFirstValue(ClaimTypes.NameIdentifier));
    private IQueryable<Parcel> ManagedParcels()
    {
        var gardenIds = GetManagedGardens().Select(g => g.Id);
        return _db.Parcels.Where(p => !p.IsDeleted && gardenIds.Contains(p.GardenId));
    }
    private IQueryable<ApplicationUser> EligibleFarmersQuery() => _db.Users.Where(u => u.AssignedGardenId != null &&
        _db.ActiveRoleMembers("Farmer").Contains(u.Id));

    private sealed record AssignmentRow(int ParcelId, ParcelAssignmentDto Assignment);

    private IQueryable<AssignmentRow> AssignmentRows(IQueryable<ParcelAssignment> assignments)
    {
        var effective = _db.EffectiveParcelAssignments();
        return assignments.AsNoTracking().Select(a => new AssignmentRow(a.ParcelId,
            new ParcelAssignmentDto(a.Id, a.FarmerId, a.Farmer.FullName, a.StartedAt, a.EndedAt,
                a.AssignedByUserId, a.EndedByUserId, effective.Any(active => active.Id == a.Id))));
    }

    private async Task PopulateAssignmentsAsync(List<ParcelResponseDto> parcels, CancellationToken ct)
    {
        if (parcels.Count == 0) return;
        var ids = parcels.Select(p => p.Id).ToArray();
        var open = _db.ParcelAssignments.Where(a => ids.Contains(a.ParcelId) && a.EndedAt == null);
        var assignments = await AssignmentRows(open).ToListAsync(ct);
        var byParcel = assignments.ToDictionary(a => a.ParcelId, a => a.Assignment);
        foreach (var parcel in parcels)
            parcel.FarmerAssignment = byParcel.GetValueOrDefault(parcel.Id);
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
