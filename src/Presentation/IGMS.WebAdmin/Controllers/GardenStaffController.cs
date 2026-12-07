using System.Security.Claims;
using IGMS.Application.DTOs;
using IGMS.Application.Interfaces;
using IGMS.WebAdmin.Models;
using IGMS.WebAdmin.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IGMS.WebAdmin.Controllers;

/// <summary>
/// "Nhân sự vườn": one page for both roles.
/// SystemAdmin manages FarmManagers and Farmers of every garden; a FarmManager manages the Farmers of their gardens.
/// All rules live in <see cref="IGardenStaffService"/> so the portal and the API behave the same.
/// </summary>
[Authorize(Roles = "SystemAdmin,FarmManager")]
[Route("GardenStaff/[action]")]
public sealed class GardenStaffController(IGardenStaffService staff, RealtimeScopeNotifier? scopeNotifier = null) : Controller
{
    [HttpGet]
    [Route("~/GardenStaff")]
    [Route("~/GardenStaff/Index")]
    public async Task<IActionResult> Index(int? gardenId, CancellationToken ct)
    {
        var gardens = await staff.GetOverviewAsync(Actor, ct);
        var selectedId = gardenId ?? gardens.FirstOrDefault()?.GardenId;
        var selected = selectedId.HasValue ? await staff.GetStaffAsync(selectedId.Value, Actor, ct) : null;
        if (gardenId.HasValue && selected == null)
        {
            TempData["ErrorMessage"] = "Không tìm thấy vườn hoặc bạn không còn quản lý vườn này.";
            return RedirectToAction(nameof(Index), new { gardenId = (int?)null });
        }

        ViewData["Title"] = "Nhân sự vườn";
        return View(new GardenStaffPageViewModel { Gardens = gardens, Selected = selected, IsAdmin = Actor.IsAdmin });
    }

    [HttpGet]
    public async Task<IActionResult> FarmerCandidates(int gardenId, string? search, CancellationToken ct) =>
        Json(await staff.GetFarmerCandidatesAsync(gardenId, Actor, search, ct));

    [HttpGet]
    [Authorize(Roles = "SystemAdmin")]
    public async Task<IActionResult> ManagerCandidates(int gardenId, string? search, CancellationToken ct) =>
        Json(await staff.GetManagerCandidatesAsync(gardenId, Actor, search, ct));

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddFarmer(int gardenId, string userId, CancellationToken ct)
    {
        var result = await staff.AddFarmerAsync(gardenId, userId, Actor, ct);
        if (result.Status == StaffResultStatus.Ok && scopeNotifier != null)
            await scopeNotifier.NotifyUsersAsync([userId], "garden_assigned", "Bạn vừa được thêm vào vườn canh tác.", ct: ct);
        return Done(gardenId, result);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveFarmer(int gardenId, string userId, CancellationToken ct)
    {
        var result = await staff.RemoveFarmerAsync(gardenId, userId, Actor, ct);
        if (result.Status == StaffResultStatus.Ok && scopeNotifier != null)
            await scopeNotifier.NotifyUsersAsync([userId], "garden_revoked", "Bạn đã được gỡ khỏi vườn canh tác và thu hồi các lô phụ trách.", ct: ct);
        return Done(gardenId, result);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> InviteFarmer(int gardenId, [Bind(Prefix = "")] InviteFarmerRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = "Hãy nhập họ tên và email hợp lệ.";
            return RedirectToAction(nameof(Index), new { gardenId });
        }
        return Done(gardenId, await staff.InviteFarmerAsync(gardenId, request, Actor, ct));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "SystemAdmin")]
    public async Task<IActionResult> AddManager(int gardenId, string userId, CancellationToken ct)
    {
        var result = await staff.AddManagerAsync(gardenId, userId, Actor, ct);
        if (result.Status == StaffResultStatus.Ok && scopeNotifier != null)
            await scopeNotifier.NotifyUsersAsync([userId], "garden_assigned", "Bạn vừa được giao quyền quản lý vườn mới.", ct: ct);
        return Done(gardenId, result);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "SystemAdmin")]
    public async Task<IActionResult> RemoveManager(int gardenId, string userId, CancellationToken ct)
    {
        var result = await staff.RemoveManagerAsync(gardenId, userId, Actor, ct);
        if (result.Status == StaffResultStatus.Ok && scopeNotifier != null)
            await scopeNotifier.NotifyUsersAsync([userId], "garden_revoked", "Quyền quản lý vườn của bạn vừa được cập nhật.", ct: ct);
        return Done(gardenId, result);
    }

    private StaffActor Actor => new(
        User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty,
        User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "Unknown",
        User.IsInRole("SystemAdmin"),
        HttpContext.Connection.RemoteIpAddress?.ToString());

    private IActionResult Done(int gardenId, StaffResult result)
    {
        TempData[result.Status == StaffResultStatus.Ok ? "SuccessMessage" : "ErrorMessage"] = result.Message;
        // A FarmManager who is no longer allowed on the garden goes back to the list.
        return RedirectToAction(nameof(Index), new { gardenId = result.Status == StaffResultStatus.Forbidden ? (int?)null : gardenId });
    }
}
