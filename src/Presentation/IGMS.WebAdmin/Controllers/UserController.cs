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

    public UserController(UserManager<ApplicationUser> userManager, RoleManager<ApplicationRole> roleManager, IGMSDbContext context)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _context = context;
    }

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
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateUserViewModel model)
    {
        await ValidateAssignmentAsync(model.Role, model.AssignedGardenId);
        if (ModelState.IsValid)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();
            var user = new ApplicationUser
            {
                UserName = model.Email,
                Email = model.Email,
                FullName = model.FullName,
                AssignedGardenId = model.AssignedGardenId,
                IsActive = true,
                EmailConfirmed = true // Auto confirm since created by admin
            };

            var result = await _userManager.CreateAsync(user, model.Password);
            if (result.Succeeded)
            {
                if (!string.IsNullOrEmpty(model.Role))
                {
                    var roleResult = await _userManager.AddToRoleAsync(user, model.Role);
                    if (!roleResult.Succeeded)
                    {
                        foreach (var error in roleResult.Errors) ModelState.AddModelError(string.Empty, error.Description);
                        await PopulateRolesAndGardens(model);
                        return View(model);
                    }
                }
                await HttpContext.RecordAuditAsync("CREATE", User.Identity?.Name ?? "admin@igms.vn", $"Tạo tài khoản {model.Email}; quyền {model.Role}; vườn {model.AssignedGardenId?.ToString() ?? "chưa phân công"}", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");
                await transaction.CommitAsync();
                TempData["SuccessMessage"] = "User created successfully.";
                return RedirectToAction(nameof(Index));
            }

            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }
        }

        await PopulateRolesAndGardens(model);
        return View(model);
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
        return View(model);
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
                    return View(model);
                }
                await _userManager.UpdateSecurityStampAsync(user);
                await HttpContext.RecordAuditAsync("UPDATE", User.Identity?.Name ?? "admin@igms.vn", $"Cập nhật tài khoản {user.Email}; quyền {model.Role}; vườn {model.AssignedGardenId?.ToString() ?? "chưa phân công"}; hoạt động: {model.IsActive}", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");
                await transaction.CommitAsync();
                TempData["SuccessMessage"] = "User updated successfully.";
                return RedirectToAction(nameof(Index));
            }

            foreach (var error in updateResult.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }
        }

        await PopulateRolesAndGardens(model);
        return View(model);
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
        TempData["SuccessMessage"] = $"User status changed to {(user.IsActive ? "Active" : "Inactive")}.";
        return RedirectToAction(nameof(Index));
    }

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
