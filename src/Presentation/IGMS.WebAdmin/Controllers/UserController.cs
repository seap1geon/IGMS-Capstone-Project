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

    public UserController(UserManager<ApplicationUser> userManager, RoleManager<ApplicationRole> roleManager, IGMSDbContext context, IGMS.Application.Interfaces.IAccountInvitationService invitations)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _context = context;
        _invitations = invitations;
    }

    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Index()
    {
        var users = await _context.Users
            .Include(u => u.AssignedGarden)
            .ToListAsync();

        var userViewModels = new List<UserListViewModel>();

        foreach (var user in users)
        {
            var roles = await _userManager.GetRolesAsync(user);
            userViewModels.Add(new UserListViewModel
            {
                Id = user.Id,
                FullName = user.FullName,
                Email = user.Email ?? string.Empty,
                Role = roles.FirstOrDefault() ?? "No Role",
                IsActive = user.IsActive,
                RequiresAccountActivation = user.RequiresAccountActivation,
                LoginLockedUntil = await _userManager.IsLockedOutAsync(user) ? user.LockoutEnd : null,
                AssignedGardenId = user.AssignedGardenId,
                AssignedGardenName = user.AssignedGarden?.Name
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
        await ValidateAssignmentAsync(model.Role, model.AssignedGardenId);
        if (ModelState.IsValid)
        {
            try
            {
                var result = await _invitations.CreateAsync(new IGMS.Application.DTOs.Auth.RegisterUserDto
                {
                    Email = model.Email, FullName = model.FullName, Role = model.Role,
                    AssignedGardenId = model.AssignedGardenId
                }, User.Identity?.Name ?? "SystemAdmin");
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

        var model = new EditUserViewModel
        {
            Id = user.Id,
            FullName = user.FullName,
            Email = user.Email ?? string.Empty,
            IsActive = user.IsActive,
            AssignedGardenId = user.AssignedGardenId,
            Role = roles.FirstOrDefault() ?? string.Empty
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
        await ValidateAssignmentAsync(model.Role, model.AssignedGardenId);
        if (user.Id == _userManager.GetUserId(User) && (!model.IsActive || model.Role != "SystemAdmin"))
            ModelState.AddModelError(string.Empty, "Bạn không thể tự khóa hoặc gỡ quyền quản trị của mình.");

        if (ModelState.IsValid)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();
            user.FullName = model.FullName;
            user.IsActive = model.IsActive;
            user.AssignedGardenId = model.AssignedGardenId;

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
                await HttpContext.RecordAuditAsync("UPDATE", User.Identity?.Name ?? "admin@igms.vn", $"Cập nhật tài khoản {user.Email}; quyền {model.Role}; vườn {model.AssignedGardenId?.ToString() ?? "chưa phân công"}; hoạt động: {model.IsActive}", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");
                await transaction.CommitAsync();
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
        TempData["SuccessMessage"] = user.IsActive ? "Đã bật lại tài khoản." : "Đã vô hiệu hóa tài khoản.";
        return RedirectToAction(nameof(Index));
    }

    private bool IsEditorRequest => Request.Headers["X-IGMS-Editor"] == "1";

    private IActionResult EditorForm(CreateUserViewModel model) =>
        IsEditorRequest ? PartialView("_CreateForm", model) : View(model);

    private IActionResult EditorForm(EditUserViewModel model) =>
        IsEditorRequest ? PartialView("_EditForm", model) : View(model);

    private async Task ValidateAssignmentAsync(string role, int? gardenId)
    {
        if (string.IsNullOrWhiteSpace(role) || !await _roleManager.RoleExistsAsync(role))
            ModelState.AddModelError("Role", "Vai trò không hợp lệ.");
        if (gardenId.HasValue && !await _context.Gardens.AnyAsync(g => g.Id == gardenId && !g.IsDeleted))
            ModelState.AddModelError("AssignedGardenId", "Vườn được chọn không tồn tại.");
    }

    private async Task PopulateRolesAndGardens(dynamic model)
    {
        var roles = await _roleManager.Roles.ToListAsync();
        model.Roles = roles.Select(r => new SelectListItem
        {
            Value = r.Name,
            Text = r.Name
        }).ToList();

        var gardens = await _context.Gardens.Where(g => !g.IsDeleted).ToListAsync();
        model.Gardens = gardens.Select(g => new SelectListItem
        {
            Value = g.Id.ToString(),
            Text = g.Name
        }).ToList();
    }
}
