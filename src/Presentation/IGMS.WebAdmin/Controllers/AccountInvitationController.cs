using IGMS.Application.Interfaces;
using IGMS.WebAdmin.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace IGMS.WebAdmin.Controllers;

[AllowAnonymous]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class AccountInvitationController(IAccountInvitationService invitations) : Controller
{
    [HttpGet("Account/Activate")]
    public async Task<IActionResult> Activate(string? userId, string? token)
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";
        var model = new ActivateAccountViewModel { UserId = userId ?? "", Token = token ?? "" };
        model.InvalidLink = !await invitations.IsValidAsync(model.UserId, model.Token);
        return View(model);
    }

    [HttpPost("Account/Activate")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("AuthRateLimit")]
    public async Task<IActionResult> Activate(ActivateAccountViewModel model)
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";
        model.InvalidLink = !await invitations.IsValidAsync(model.UserId, model.Token);
        if (model.InvalidLink || !ModelState.IsValid) return View(model);
        var result = await invitations.ActivateAsync(model.UserId, model.Token, model.Password);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors) ModelState.AddModelError(string.Empty, error.Description);
            model.InvalidLink = result.Errors.Any(e => e.Code is "InvalidInvitation" or "ConcurrencyFailure");
            return View(model);
        }
        TempData["SuccessMessage"] = "Đã xác nhận email và đặt mật khẩu. Bạn có thể đăng nhập vào IGMS.";
        return RedirectToAction("Login", "Account");
    }
}
