using IGMS.Domain.Entities;
using IGMS.Persistence;
using IGMS.WebAdmin.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace IGMS.WebAdmin.Controllers;

[Authorize(Roles = "SystemAdmin")]
public class UserController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<ApplicationRole> _roleManager;
    private readonly IGMSDbContext _context;
    private readonly IGMS.Application.Interfaces.IAccountInvitationService _invitations;
    private readonly IGMS.Application.Interfaces.IStaffNotificationService _staffNotifications;

    public UserController(
        UserManager<ApplicationUser> userManager,
        RoleManager<ApplicationRole> roleManager,
        IGMSDbContext context,
        IGMS.Application.Interfaces.IAccountInvitationService invitations,
        IGMS.Application.Interfaces.IStaffNotificationService staffNotifications)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _context = context;
        _invitations = invitations;
        _staffNotifications = staffNotifications;
    }

    public async Task<IActionResult> Index()
    {
        var users = await _context.Users
            .Include(u => u.AssignedGarden)
            .ToListAsync();

        // FarmManagers can manage several gardens (GardenManagerAssignments); show them all in the list.
        var managedGardens = (await _context.GardenManagerAssignments.AsNoTracking()
                .Where(a => a.EndedAt == null && !a.Garden.IsDeleted)
                .Select(a => new { a.ManagerUserId, a.Garden.Name })
                .ToListAsync())
            .GroupBy(a => a.ManagerUserId)
            .ToDictionary(g => g.Key, g => string.Join(", ", g.Select(a => a.Name).OrderBy(name => name)));

        var userViewModels = new List<UserListViewModel>();

        foreach (var user in users)
        {
            var roles = await _userManager.GetRolesAsync(user);
            userViewModels.Add(new UserListViewModel
            {
                Id = user.Id,
                FullName = user.FullName,
                Email = user.Email ?? string.Empty,
                Role = roles.FirstOrDefault() ?? "Chưa phân quyền",
                IsActive = user.IsActive,
                RequiresAccountActivation = user.RequiresAccountActivation,
                AssignedGardenId = user.AssignedGardenId,
                AssignedGardenName = roles.Contains("FarmManager")
                    ? managedGardens.GetValueOrDefault(user.Id)
                    : user.AssignedGarden?.Name
            });
        }

        return View(userViewModels);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var model = new CreateUserViewModel();
        await PopulateRolesAndGardens(model);
        return EditorForm(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("InvitationRateLimit")]
    public async Task<IActionResult> Create(CreateUserViewModel model)
    {
        model.AssignedGardenIds = model.AssignedGardenIds.Distinct().ToList();
        var effectiveFarmerGardenId = model.Role == "Farmer" ? model.AssignedGardenId : null;
        await ValidateAssignmentAsync(model.Role, effectiveFarmerGardenId, model.AssignedGardenIds);
        if (ModelState.IsValid)
        {
            try
            {
                var actorDisplay = User.Identity?.Name ?? "SystemAdmin";
                var actorId = _userManager.GetUserId(User) ?? string.Empty;
                var result = await _invitations.CreateAsync(new IGMS.Application.DTOs.Auth.RegisterUserDto
                {
                    Email = model.Email, FullName = model.FullName, Role = model.Role,
                    AssignedGardenId = effectiveFarmerGardenId
                }, actorDisplay);

                var createdUser = await _userManager.FindByEmailAsync(model.Email.Trim());
                if (createdUser != null)
                {
                    if (model.Role == "FarmManager" && model.AssignedGardenIds.Count > 0)
                    {
                        var now = DateTime.UtcNow;
                        var gardens = await _context.Gardens.AsNoTracking()
                            .Where(g => model.AssignedGardenIds.Contains(g.Id) && !g.IsDeleted)
                            .Select(g => new { g.Id, g.Name })
                            .ToListAsync();
                        foreach (var garden in gardens)
                        {
                            _context.GardenManagerAssignments.Add(new GardenManagerAssignment
                            {
                                GardenId = garden.Id,
                                ManagerUserId = createdUser.Id,
                                Source = GardenManagerAssignment.SourceAdmin,
                                AssignedByUserId = actorId,
                                StartedAt = now
                            });
                            await HttpContext.RecordAuditAsync("GardenStaff", actorDisplay,
                                $"Giao quản lý vườn #{garden.Id} ({garden.Name}) cho {createdUser.Email}.",
                                HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");
                        }
                        await _context.SaveChangesAsync();
                        foreach (var garden in gardens)
                        {
                            await _staffNotifications.NotifyManagerAssignedAsync(garden.Id, garden.Name, createdUser.Id, actorId, actorDisplay);
                        }
                    }
                    else if (model.Role == "Farmer" && effectiveFarmerGardenId is int gardenId)
                    {
                        var gardenName = await _context.Gardens.AsNoTracking()
                            .Where(g => g.Id == gardenId && !g.IsDeleted)
                            .Select(g => g.Name)
                            .FirstOrDefaultAsync();
                        if (gardenName != null)
                        {
                            await _staffNotifications.NotifyFarmerAssignedAsync(gardenId, gardenName, createdUser.Id, actorId, actorDisplay);
                        }
                    }
                }

                TempData[result.EmailSent ? "SuccessMessage" : "ErrorMessage"] = result.Message;
                return IsEditorRequest ? NoContent() : RedirectToAction(nameof(Index));
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
            }
        }

        await PopulateRolesAndGardens(model);
        return EditorForm(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("InvitationRateLimit")]
    public async Task<IActionResult> ResendInvitation(string id)
    {
        try
        {
            var result = await _invitations.ResendAsync(id, User.Identity?.Name ?? "SystemAdmin");
            TempData[result.EmailSent ? "SuccessMessage" : "ErrorMessage"] = result.Message;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            TempData["ErrorMessage"] = ex.Message;
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        if (string.IsNullOrEmpty(id)) return NotFound();

        var user = await _userManager.FindByIdAsync(id);
        if (user == null) return NotFound();

        var roles = await _userManager.GetRolesAsync(user);

        var role = roles.FirstOrDefault() ?? string.Empty;
        var assignedGardenIds = role == "FarmManager"
            ? await _context.GardenManagerAssignments.AsNoTracking()
                .Where(a => a.ManagerUserId == user.Id && a.EndedAt == null && !a.Garden.IsDeleted)
                .Select(a => a.GardenId)
                .ToListAsync()
            : new List<int>();

        var originalGardenName = user.AssignedGardenId is int origId
            ? await _context.Gardens.AsNoTracking().Where(g => g.Id == origId && !g.IsDeleted).Select(g => g.Name).FirstOrDefaultAsync()
            : null;

        var model = new EditUserViewModel
        {
            Id = user.Id,
            FullName = user.FullName,
            Email = user.Email ?? string.Empty,
            IsActive = user.IsActive,
            AssignedGardenId = user.AssignedGardenId,
            AssignedGardenIds = assignedGardenIds,
            OriginalAssignedGardenId = user.AssignedGardenId,
            OriginalAssignedGardenName = originalGardenName,
            Role = role
        };

        await PopulateRolesAndGardens(model);
        return EditorForm(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(EditUserViewModel model)
    {
        var user = await _userManager.FindByIdAsync(model.Id);
        if (user == null) return NotFound();

        model.Email = user.Email ?? string.Empty;
        model.OriginalAssignedGardenId = user.AssignedGardenId;
        model.OriginalAssignedGardenName = user.AssignedGardenId is int origId
            ? await _context.Gardens.AsNoTracking().Where(g => g.Id == origId && !g.IsDeleted).Select(g => g.Name).FirstOrDefaultAsync()
            : null;
        model.AssignedGardenIds = model.AssignedGardenIds.Distinct().ToList();
        var effectiveFarmerGardenId = model.Role == "Farmer" ? model.AssignedGardenId : null;
        await ValidateAssignmentAsync(model.Role, effectiveFarmerGardenId, model.AssignedGardenIds, user, model.ConfirmGardenTransfer);
        if (user.Id == _userManager.GetUserId(User) && (!model.IsActive || model.Role != "SystemAdmin"))
            ModelState.AddModelError(string.Empty, "Bạn không thể tự khóa hoặc gỡ quyền quản trị của mình.");

        if (ModelState.IsValid)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();
            var previousRoles = await _userManager.GetRolesAsync(user);
            var previousFarmerGardenId = user.AssignedGardenId;
            var now = DateTime.UtcNow;
            var actorId = _userManager.GetUserId(User) ?? string.Empty;
            var actorDisplay = User.Identity?.Name ?? "admin@igms.vn";

            (int GardenId, string GardenName, int EndedParcelCount)? farmerRemoved = null;
            (int GardenId, string GardenName)? farmerAdded = null;
            var removedManagerGardens = new List<(int GardenId, string GardenName)>();
            var addedManagerGardens = new List<(int GardenId, string GardenName)>();

            // Leaving a garden (or the Farmer role) ends the farmer's parcel assignments in that garden.
            if (previousFarmerGardenId is int previousGardenId && previousGardenId != effectiveFarmerGardenId)
            {
                var openParcels = await _context.ParcelAssignments
                    .Where(a => a.FarmerId == user.Id && a.EndedAt == null && a.Parcel.GardenId == previousGardenId)
                    .ToListAsync();
                foreach (var assignment in openParcels)
                {
                    assignment.EndedAt = now;
                    assignment.EndedByUserId = actorId;
                }

                var previousGardenName = await _context.Gardens.AsNoTracking()
                    .Where(g => g.Id == previousGardenId)
                    .Select(g => g.Name)
                    .FirstOrDefaultAsync();
                if (previousGardenName != null)
                {
                    farmerRemoved = (previousGardenId, previousGardenName, openParcels.Count);
                }
            }

            if (model.Role == "Farmer" && effectiveFarmerGardenId is int newGardenId && previousFarmerGardenId != newGardenId)
            {
                var newGardenName = await _context.Gardens.AsNoTracking()
                    .Where(g => g.Id == newGardenId && !g.IsDeleted)
                    .Select(g => g.Name)
                    .FirstOrDefaultAsync();
                if (newGardenName != null)
                {
                    farmerAdded = (newGardenId, newGardenName);
                }
            }

            var openManagerAssignments = await _context.GardenManagerAssignments
                .Include(a => a.Garden)
                .Where(a => a.ManagerUserId == user.Id && a.EndedAt == null)
                .ToListAsync();

            if (model.Role != "FarmManager")
            {
                // Losing (or not holding) the FarmManager role ends open garden management assignments.
                foreach (var assignment in openManagerAssignments)
                {
                    assignment.EndedAt = now;
                    assignment.EndedByUserId = actorId;
                    removedManagerGardens.Add((assignment.GardenId, assignment.Garden.Name));
                }
            }
            else
            {
                var desiredSet = model.AssignedGardenIds.ToHashSet();
                foreach (var assignment in openManagerAssignments)
                {
                    if (!desiredSet.Contains(assignment.GardenId))
                    {
                        assignment.EndedAt = now;
                        assignment.EndedByUserId = actorId;
                        removedManagerGardens.Add((assignment.GardenId, assignment.Garden.Name));
                    }
                }

                var existingIds = openManagerAssignments.Select(a => a.GardenId).ToHashSet();
                var toAddIds = desiredSet.Where(id => !existingIds.Contains(id)).ToList();
                if (toAddIds.Count > 0)
                {
                    var toAddGardens = await _context.Gardens.AsNoTracking()
                        .Where(g => toAddIds.Contains(g.Id) && !g.IsDeleted)
                        .Select(g => new { g.Id, g.Name })
                        .ToListAsync();
                    foreach (var garden in toAddGardens)
                    {
                        _context.GardenManagerAssignments.Add(new GardenManagerAssignment
                        {
                            GardenId = garden.Id,
                            ManagerUserId = user.Id,
                            Source = GardenManagerAssignment.SourceAdmin,
                            AssignedByUserId = actorId,
                            StartedAt = now
                        });
                        addedManagerGardens.Add((garden.Id, garden.Name));
                    }
                }
            }

            user.FullName = model.FullName;
            user.IsActive = model.IsActive;
            user.AssignedGardenId = effectiveFarmerGardenId;

            var updateResult = await _userManager.UpdateAsync(user);
            if (updateResult.Succeeded)
            {
                var currentRoles = await _userManager.GetRolesAsync(user);
                var removeResult = await _userManager.RemoveFromRolesAsync(user, currentRoles);
                
                var roleResult = removeResult.Succeeded
                    ? await _userManager.AddToRoleAsync(user, model.Role)
                    : removeResult;
                if (!roleResult.Succeeded)
                {
                    foreach (var error in roleResult.Errors) ModelState.AddModelError(string.Empty, error.Description);
                    await PopulateRolesAndGardens(model);
                    return EditorForm(model);
                }
                await _userManager.UpdateSecurityStampAsync(user);
                var gardenAuditLabel = model.Role == "FarmManager"
                    ? (model.AssignedGardenIds.Count == 0 ? "chưa phân công" : string.Join(",", model.AssignedGardenIds))
                    : (effectiveFarmerGardenId?.ToString() ?? "chưa phân công");
                await HttpContext.RecordAuditAsync("UPDATE", actorDisplay, $"Cập nhật tài khoản {user.Email}; quyền {model.Role}; vườn {gardenAuditLabel}; hoạt động: {model.IsActive}", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");
                await transaction.CommitAsync();

                if (farmerRemoved is { } removedFarmer)
                    await _staffNotifications.NotifyFarmerRemovedAsync(removedFarmer.GardenId, removedFarmer.GardenName, user.Id, removedFarmer.EndedParcelCount, actorId, actorDisplay);
                if (farmerAdded is { } addedFarmer)
                    await _staffNotifications.NotifyFarmerAssignedAsync(addedFarmer.GardenId, addedFarmer.GardenName, user.Id, actorId, actorDisplay);
                foreach (var garden in removedManagerGardens)
                    await _staffNotifications.NotifyManagerRemovedAsync(garden.GardenId, garden.GardenName, user.Id, actorId, actorDisplay);
                foreach (var garden in addedManagerGardens)
                    await _staffNotifications.NotifyManagerAssignedAsync(garden.GardenId, garden.GardenName, user.Id, actorId, actorDisplay);

                var scopeNotifier = HttpContext.RequestServices.GetService<IGMS.WebAdmin.Services.RealtimeScopeNotifier>();
                if (scopeNotifier != null)
                {
                    await scopeNotifier.NotifyUsersAsync(
                        [user.Id],
                        user.IsActive ? "account_updated" : "account_locked",
                        user.IsActive
                            ? "Thông tin hoặc phân quyền tài khoản của bạn vừa được cập nhật."
                            : "Tài khoản của bạn vừa bị quản trị viên khóa.",
                        forceLogout: !user.IsActive);
                }

                TempData["SuccessMessage"] = "Đã lưu thay đổi tài khoản.";
                return IsEditorRequest ? NoContent() : RedirectToAction(nameof(Index));
            }

            foreach (var error in updateResult.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }
        }

        await PopulateRolesAndGardens(model);
        return EditorForm(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleStatus(string id)
    {
        if (string.IsNullOrEmpty(id)) return NotFound();

        var user = await _userManager.FindByIdAsync(id);
        if (user == null) return NotFound();
        if (user.Id == _userManager.GetUserId(User))
        {
            TempData["ErrorMessage"] = "Bạn không thể tự khóa tài khoản đang đăng nhập.";
            return RedirectToAction(nameof(Index));
        }

        user.IsActive = !user.IsActive;
        var result = await _userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = string.Join("; ", result.Errors.Select(e => e.Description));
            return RedirectToAction(nameof(Index));
        }
        await _userManager.UpdateSecurityStampAsync(user);

        await HttpContext.RecordAuditAsync("UPDATE", User.Identity?.Name ?? "admin@igms.vn", $"Đổi trạng thái tài khoản {user.Email} thành {(user.IsActive ? "Active" : "Inactive")}", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");
        var scopeNotifier = HttpContext.RequestServices.GetService<IGMS.WebAdmin.Services.RealtimeScopeNotifier>();
        if (scopeNotifier != null)
        {
            await scopeNotifier.NotifyUsersAsync(
                [user.Id],
                user.IsActive ? "account_unlocked" : "account_locked",
                user.IsActive
                    ? "Tài khoản của bạn vừa được quản trị viên mở khóa."
                    : "Tài khoản của bạn vừa bị quản trị viên khóa.",
                forceLogout: !user.IsActive);
        }
        TempData["SuccessMessage"] = user.IsActive ? "Đã mở khóa tài khoản." : "Đã khóa tài khoản.";
        return RedirectToAction(nameof(Index));
    }

    private bool IsEditorRequest => Request.Headers["X-IGMS-Editor"] == "1";

    private IActionResult EditorForm(CreateUserViewModel model) =>
        IsEditorRequest ? PartialView("_CreateForm", model) : View(model);

    private IActionResult EditorForm(EditUserViewModel model) =>
        IsEditorRequest ? PartialView("_EditForm", model) : View(model);

    /// <summary>
    /// Farmer belongs to at most one garden (AssignedGardenId) and must leave it before joining another.
    /// FarmManager can manage multiple gardens via GardenManagerAssignments.
    /// </summary>
    private async Task ValidateAssignmentAsync(string role, int? gardenId, IReadOnlyCollection<int>? gardenIds, ApplicationUser? existing = null, bool confirmGardenTransfer = false)
    {
        if (string.IsNullOrWhiteSpace(role) || !await _roleManager.RoleExistsAsync(role))
            ModelState.AddModelError("Role", "Vai trò không hợp lệ.");

        if (role == "Farmer")
        {
            if (gardenId.HasValue && !await _context.Gardens.AnyAsync(g => g.Id == gardenId && !g.IsDeleted))
                ModelState.AddModelError("AssignedGardenId", "Vườn được chọn không tồn tại.");

            if (!confirmGardenTransfer && existing?.AssignedGardenId is int currentGardenId && gardenId.HasValue && gardenId != currentGardenId)
            {
                var currentGarden = await _context.Gardens.Where(g => g.Id == currentGardenId && !g.IsDeleted).Select(g => g.Name).FirstOrDefaultAsync();
                if (currentGarden != null)
                    ModelState.AddModelError("AssignedGardenId",
                        $"Nông hộ đang thuộc vườn “{currentGarden}”. Vui lòng xác nhận bỏ vườn cũ trước khi chuyển sang vườn khác.");
            }
        }
        else if (role == "FarmManager" && gardenIds is { Count: > 0 })
        {
            var distinctIds = gardenIds.Distinct().ToList();
            var validCount = await _context.Gardens.CountAsync(g => distinctIds.Contains(g.Id) && !g.IsDeleted);
            if (validCount != distinctIds.Count)
                ModelState.AddModelError("AssignedGardenIds", "Một hoặc nhiều vườn được chọn không tồn tại.");
        }
    }

    private async Task PopulateRolesAndGardens(dynamic model)
    {
        var roles = await _roleManager.Roles.ToListAsync();
        model.Roles = roles.Select(r => new SelectListItem
        {
            Value = r.Name,
            Text = r.Name
        }).ToList();

        var gardens = await _context.Gardens.Where(g => !g.IsDeleted).OrderBy(g => g.Name).ToListAsync();
        model.Gardens = gardens.Select(g => new SelectListItem
        {
            Value = g.Id.ToString(),
            Text = g.Name
        }).ToList();

        // Thông tin phụ cho ô chọn vườn: địa điểm, số lô và các quản lý khác đang phụ trách vườn.
        object current = model;
        var editingUserId = (current as EditUserViewModel)?.Id;
        var parcelCounts = await _context.Parcels.AsNoTracking()
            .Where(p => !p.IsDeleted)
            .GroupBy(p => p.GardenId)
            .Select(g => new { GardenId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.GardenId, x => x.Count);
        var managers = (await _context.GardenManagerAssignments.AsNoTracking()
                .Where(a => a.EndedAt == null && a.ManagerUserId != editingUserId)
                .Select(a => new { a.GardenId, Name = a.Manager.FullName != "" ? a.Manager.FullName : a.Manager.Email })
                .ToListAsync())
            .GroupBy(a => a.GardenId)
            .ToDictionary(g => g.Key, g => g.Select(a => a.Name ?? "").Where(n => n != "").Distinct().ToList());
        model.GardenOptions = gardens.Select(g => new GardenPickerOption(
            g.Id, g.Name, g.Location,
            parcelCounts.GetValueOrDefault(g.Id),
            managers.GetValueOrDefault(g.Id) ?? new List<string>())).ToList();
    }
}
