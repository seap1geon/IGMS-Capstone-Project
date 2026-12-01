using IGMS.Application.DTOs;
using IGMS.Application.DTOs.Auth;
using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using IGMS.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IGMS.Infrastructure.Services;

/// <inheritdoc cref="IGardenStaffService"/>
public sealed class GardenStaffService(
    IGMSDbContext db,
    IAccountInvitationService invitations,
    IStaffNotificationService staffNotifications,
    ILogger<GardenStaffService> logger) : IGardenStaffService
{
    private const string FarmerRole = "Farmer";
    private const string ManagerRole = "FarmManager";

    public async Task<IReadOnlyList<GardenStaffSummaryDto>> GetOverviewAsync(StaffActor actor, CancellationToken ct)
    {
        var gardens = await VisibleGardens(actor).AsNoTracking()
            .OrderBy(g => g.Name).ThenBy(g => g.Id)
            .Select(g => new
            {
                g.Id,
                g.Name,
                g.Location,
                Managers = g.ManagerAssignments.Where(a => a.EndedAt == null).OrderBy(a => a.StartedAt).Select(a => a.Manager.FullName).ToList(),
                FarmerCount = UsersInRole(FarmerRole).Count(u => u.AssignedGardenId == g.Id)
            })
            .ToListAsync(ct);
        return gardens.Select(g => new GardenStaffSummaryDto(g.Id, g.Name, g.Location, g.Managers.Count, g.FarmerCount, g.Managers)).ToList();
    }

    public async Task<GardenStaffDto?> GetStaffAsync(int gardenId, StaffActor actor, CancellationToken ct)
    {
        var garden = await VisibleGardens(actor).AsNoTracking()
            .Where(g => g.Id == gardenId)
            .Select(g => new { g.Id, g.Name, g.Location })
            .SingleOrDefaultAsync(ct);
        if (garden == null) return null;

        var managers = await db.GardenManagerAssignments.AsNoTracking()
            .Where(a => a.GardenId == gardenId && a.EndedAt == null)
            .OrderBy(a => a.StartedAt)
            .Select(a => new { a.ManagerUserId, a.Manager.FullName, a.Manager.Email, a.Source, a.StartedAt, a.AssignedByUserId })
            .ToListAsync(ct);
        var assignerIds = managers.Select(m => m.AssignedByUserId).Distinct().ToList();
        var assigners = await db.Users.AsNoTracking()
            .Where(u => assignerIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FullName, ct);

        var farmers = await UsersInRole(FarmerRole).AsNoTracking()
            .Where(u => u.AssignedGardenId == gardenId)
            .OrderBy(u => u.FullName).ThenBy(u => u.Email)
            .Select(u => new { u.Id, u.FullName, u.Email, u.RequiresAccountActivation })
            .ToListAsync(ct);
        var parcels = await db.ParcelAssignments.AsNoTracking()
            .Where(a => a.EndedAt == null && a.Parcel.GardenId == gardenId && !a.Parcel.IsDeleted)
            .OrderBy(a => a.Parcel.Name)
            .Select(a => new { a.FarmerId, a.ParcelId, a.Parcel.Name })
            .ToListAsync(ct);

        return new GardenStaffDto(
            garden.Id,
            garden.Name,
            garden.Location,
            actor.IsAdmin,
            managers.Select(m => new GardenManagerDto(m.ManagerUserId, m.FullName, m.Email ?? string.Empty, m.Source, m.StartedAt,
                assigners.GetValueOrDefault(m.AssignedByUserId))).ToList(),
            farmers.Select(f => new GardenFarmerDto(f.Id, f.FullName, f.Email ?? string.Empty, f.RequiresAccountActivation,
                parcels.Where(p => p.FarmerId == f.Id).Select(p => new GardenFarmerParcelDto(p.ParcelId, p.Name)).ToList())).ToList());
    }

    public async Task<IReadOnlyList<StaffCandidateDto>> GetFarmerCandidatesAsync(int gardenId, StaffActor actor, string? search, CancellationToken ct)
    {
        if (!await CanStaffGardenAsync(gardenId, actor, ct)) return [];
        var query = UsersInRole(FarmerRole).AsNoTracking().Where(u => u.AssignedGardenId != gardenId || u.AssignedGardenId == null);
        query = ApplySearch(query, search);
        var rows = await query
            .Select(u => new
            {
                u.Id,
                u.FullName,
                u.Email,
                u.AssignedGardenId,
                GardenName = db.Gardens.Where(g => g.Id == u.AssignedGardenId && !g.IsDeleted).Select(g => g.Name).FirstOrDefault()
            })
            .OrderBy(u => u.GardenName != null).ThenBy(u => u.FullName)
            .Take(50)
            .ToListAsync(ct);
        return rows.Select(u => new StaffCandidateDto(u.Id, u.FullName, u.Email ?? string.Empty,
            u.GardenName == null ? null : u.AssignedGardenId, u.GardenName, u.GardenName == null)).ToList();
    }

    public async Task<IReadOnlyList<StaffCandidateDto>> GetManagerCandidatesAsync(int gardenId, StaffActor actor, string? search, CancellationToken ct)
    {
        if (!actor.IsAdmin || !await db.Gardens.AnyAsync(g => g.Id == gardenId && !g.IsDeleted, ct)) return [];
        var query = UsersInRole(ManagerRole).AsNoTracking()
            .Where(u => !u.RequiresAccountActivation
                && !db.GardenManagerAssignments.Any(a => a.GardenId == gardenId && a.ManagerUserId == u.Id && a.EndedAt == null));
        query = ApplySearch(query, search);
        var rows = await query
            .Select(u => new
            {
                u.Id,
                u.FullName,
                u.Email,
                GardenCount = db.GardenManagerAssignments.Count(a => a.ManagerUserId == u.Id && a.EndedAt == null && !a.Garden.IsDeleted)
            })
            .OrderBy(u => u.FullName)
            .Take(50)
            .ToListAsync(ct);
        // A FarmManager can manage several gardens, so every candidate is available; the note shows the current load.
        return rows.Select(u => new StaffCandidateDto(u.Id, u.FullName, u.Email ?? string.Empty, null,
            u.GardenCount == 0 ? null : $"Đang quản lý {u.GardenCount} vườn", true)).ToList();
    }

    public async Task<StaffResult> AddFarmerAsync(int gardenId, string farmerId, StaffActor actor, CancellationToken ct)
    {
        var garden = await StaffableGardenAsync(gardenId, actor, ct);
        if (garden == null) return StaffResult.Forbidden();

        var farmer = await UsersInRole(FarmerRole).SingleOrDefaultAsync(u => u.Id == farmerId, ct);
        if (farmer == null) return StaffResult.NotFound("Không tìm thấy tài khoản nông hộ đang hoạt động.");
        if (farmer.AssignedGardenId == gardenId) return StaffResult.Ok($"{farmer.FullName} đã thuộc vườn này.");

        if (farmer.AssignedGardenId is int otherGardenId)
        {
            var otherGarden = await db.Gardens.Where(g => g.Id == otherGardenId && !g.IsDeleted).Select(g => g.Name).FirstOrDefaultAsync(ct);
            if (otherGarden != null)
                return StaffResult.Conflict($"{farmer.FullName} đang thuộc vườn “{otherGarden}”. Cần bỏ phân công ở vườn đó trước khi thêm vào vườn này.");
        }

        farmer.AssignedGardenId = gardenId;
        farmer.UpdatedAt = DateTime.UtcNow;
        Audit(actor, "GardenStaff", $"Thêm nông hộ {farmer.Email} vào vườn #{gardenId} ({garden.Name}).");
        await db.SaveChangesAsync(ct);
        await staffNotifications.NotifyFarmerAssignedAsync(gardenId, garden.Name, farmer.Id, actor.UserId, actor.Display, ct);
        return StaffResult.Ok($"Đã thêm {farmer.FullName} vào vườn {garden.Name}.");
    }

    public async Task<StaffResult> RemoveFarmerAsync(int gardenId, string farmerId, StaffActor actor, CancellationToken ct)
    {
        var garden = await StaffableGardenAsync(gardenId, actor, ct);
        if (garden == null) return StaffResult.Forbidden();

        var farmer = await UsersInRole(FarmerRole).SingleOrDefaultAsync(u => u.Id == farmerId && u.AssignedGardenId == gardenId, ct);
        if (farmer == null) return StaffResult.NotFound("Nông hộ không thuộc vườn này.");

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var now = DateTime.UtcNow;
        var openAssignments = await db.ParcelAssignments
            .Where(a => a.FarmerId == farmerId && a.EndedAt == null && a.Parcel.GardenId == gardenId)
            .ToListAsync(ct);
        foreach (var assignment in openAssignments)
        {
            assignment.EndedAt = now;
            assignment.EndedByUserId = actor.UserId;
        }

        farmer.AssignedGardenId = null;
        farmer.UpdatedAt = now;
        Audit(actor, "GardenStaff",
            $"Bỏ nông hộ {farmer.Email} khỏi vườn #{gardenId} ({garden.Name}); kết thúc {openAssignments.Count} phân công lô.");
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await staffNotifications.NotifyFarmerRemovedAsync(gardenId, garden.Name, farmer.Id, openAssignments.Count, actor.UserId, actor.Display, ct);
        return StaffResult.Ok(openAssignments.Count == 0
            ? $"Đã bỏ {farmer.FullName} khỏi vườn {garden.Name}."
            : $"Đã bỏ {farmer.FullName} khỏi vườn {garden.Name} và kết thúc phân công {openAssignments.Count} lô.");
    }

    public async Task<StaffResult> InviteFarmerAsync(int gardenId, InviteFarmerRequest request, StaffActor actor, CancellationToken ct)
    {
        var garden = await StaffableGardenAsync(gardenId, actor, ct);
        if (garden == null) return StaffResult.Forbidden();

        var email = request.Email.Trim();
        var normalized = email.ToUpperInvariant();
        if (await db.Users.AnyAsync(u => u.NormalizedEmail == normalized, ct))
            return StaffResult.Conflict("Email này đã có tài khoản. Hãy chọn nông hộ trong danh sách “Chọn nông hộ có sẵn”.");

        try
        {
            // Role is fixed to Farmer: a FarmManager can never create other roles through this flow.
            var result = await invitations.CreateAsync(new RegisterUserDto
            {
                Email = email,
                FullName = request.FullName.Trim(),
                Role = FarmerRole,
                AssignedGardenId = gardenId
            }, actor.Display);
            return StaffResult.Ok(result.EmailSent
                ? $"Đã gửi lời mời tới {email}. Tài khoản sẽ thuộc vườn {garden.Name} sau khi kích hoạt."
                : $"Đã tạo tài khoản cho {email} nhưng chưa gửi được email mời: {result.Message}");
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return StaffResult.Invalid(ex.Message);
        }
    }

    public async Task<StaffResult> AddManagerAsync(int gardenId, string managerId, StaffActor actor, CancellationToken ct)
    {
        if (!actor.IsAdmin) return StaffResult.Forbidden("Chỉ quản trị viên được giao quản lý vườn.");
        var garden = await db.Gardens.SingleOrDefaultAsync(g => g.Id == gardenId && !g.IsDeleted, ct);
        if (garden == null) return StaffResult.NotFound("Không tìm thấy vườn.");

        var manager = await UsersInRole(ManagerRole).SingleOrDefaultAsync(u => u.Id == managerId && !u.RequiresAccountActivation, ct);
        if (manager == null) return StaffResult.NotFound("Không tìm thấy tài khoản quản lý vùng trồng đang hoạt động.");
        if (await db.GardenManagerAssignments.AnyAsync(a => a.GardenId == gardenId && a.ManagerUserId == managerId && a.EndedAt == null, ct))
            return StaffResult.Ok($"{manager.FullName} đã quản lý vườn này.");

        db.GardenManagerAssignments.Add(new GardenManagerAssignment
        {
            GardenId = gardenId,
            ManagerUserId = managerId,
            Source = GardenManagerAssignment.SourceAdmin,
            AssignedByUserId = actor.UserId,
            StartedAt = DateTime.UtcNow
        });
        Audit(actor, "GardenStaff", $"Giao quản lý vườn #{gardenId} ({garden.Name}) cho {manager.Email}.");
        var saveResult = await SaveAsync($"Đã giao vườn {garden.Name} cho {manager.FullName}.", ct);
        if (saveResult.Status == StaffResultStatus.Ok)
            await staffNotifications.NotifyManagerAssignedAsync(gardenId, garden.Name, manager.Id, actor.UserId, actor.Display, ct);
        return saveResult;
    }

    public async Task<StaffResult> RemoveManagerAsync(int gardenId, string managerId, StaffActor actor, CancellationToken ct)
    {
        if (!actor.IsAdmin) return StaffResult.Forbidden("Chỉ quản trị viên được thu hồi quản lý vườn.");
        var assignment = await db.GardenManagerAssignments
            .Include(a => a.Manager)
            .Include(a => a.Garden)
            .SingleOrDefaultAsync(a => a.GardenId == gardenId && a.ManagerUserId == managerId && a.EndedAt == null, ct);
        if (assignment == null) return StaffResult.NotFound("Người này không còn quản lý vườn.");

        assignment.EndedAt = DateTime.UtcNow;
        assignment.EndedByUserId = actor.UserId;
        Audit(actor, "GardenStaff", $"Thu hồi quyền quản lý vườn #{gardenId} ({assignment.Garden.Name}) của {assignment.Manager.Email}.");
        var saveResult = await SaveAsync($"Đã thu hồi quyền quản lý vườn {assignment.Garden.Name} của {assignment.Manager.FullName}.", ct);
        if (saveResult.Status == StaffResultStatus.Ok)
            await staffNotifications.NotifyManagerRemovedAsync(gardenId, assignment.Garden.Name, assignment.ManagerUserId, actor.UserId, actor.Display, ct);
        return saveResult;
    }

    // ------------------------------------------------------------------ helpers

    private IQueryable<ApplicationUser> UsersInRole(string roleName) =>
        from user in db.Users
        join membership in db.UserRoles on user.Id equals membership.UserId
        join role in db.Roles on membership.RoleId equals role.Id
        where role.Name == roleName && user.IsActive
        select user;

    private static IQueryable<ApplicationUser> ApplySearch(IQueryable<ApplicationUser> query, string? search)
    {
        var text = search?.Trim();
        return string.IsNullOrEmpty(text)
            ? query
            : query.Where(u => u.FullName.Contains(text) || (u.Email != null && u.Email.Contains(text)));
    }

    private IQueryable<Garden> VisibleGardens(StaffActor actor) =>
        actor.IsAdmin ? db.Gardens.Where(g => !g.IsDeleted) : db.ManagedGardens(actor.UserId);

    private Task<bool> CanStaffGardenAsync(int gardenId, StaffActor actor, CancellationToken ct) =>
        VisibleGardens(actor).AnyAsync(g => g.Id == gardenId, ct);

    private Task<Garden?> StaffableGardenAsync(int gardenId, StaffActor actor, CancellationToken ct) =>
        VisibleGardens(actor).SingleOrDefaultAsync(g => g.Id == gardenId, ct);

    private void Audit(StaffActor actor, string action, string description) => db.AdminAuditLogs.Add(new AdminAuditLog
    {
        Action = action,
        Actor = actor.Display,
        Description = description,
        IpAddress = actor.IpAddress ?? "Unknown"
    });

    private async Task<StaffResult> SaveAsync(string successMessage, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return StaffResult.Ok(successMessage);
        }
        catch (DbUpdateException ex)
        {
            // Filtered unique index: two admins assigning the same manager at once.
            logger.LogWarning(ex, "Garden staff change conflicted");
            return StaffResult.Conflict("Phân công vừa được thay đổi bởi người khác. Tải lại trang và thử lại.");
        }
    }
}
