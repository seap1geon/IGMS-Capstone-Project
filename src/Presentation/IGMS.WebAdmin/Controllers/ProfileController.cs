using IGMS.Domain.Entities;
using IGMS.WebAdmin.Models;
using IGMS.Application.Interfaces;
using IGMS.Persistence;
using Microsoft.AspNetCore.Authentication;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.Encodings.Web;

namespace IGMS.WebAdmin.Controllers;

[Authorize]
public class ProfileController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly UrlEncoder _urlEncoder;
    private readonly IAuthService _authService;
    private readonly IGMSDbContext _db;

    private const string AuthenticatorUriFormat = "otpauth://totp/{0}:{1}?secret={2}&issuer={0}&digits=6";

    public ProfileController(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        UrlEncoder urlEncoder,
        IAuthService authService,
        IGMSDbContext db)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _urlEncoder = urlEncoder;
        _authService = authService;
        _db = db;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return NotFound($"Không thể tải thông tin người dùng (ID '{_userManager.GetUserId(User)}').");
        }

        await SetFarmerSidebarContextAsync(user);

        var model = new ProfileViewModel
        {
            FullName = user.FullName,
            Email = user.Email ?? "",
            PhoneNumber = user.PhoneNumber ?? "",
            Is2faEnabled = await _userManager.GetTwoFactorEnabledAsync(user)
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateProfile(ProfileViewModel model)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return NotFound();

        if (ModelState.IsValid)
        {
            user.FullName = model.FullName;
            user.PhoneNumber = model.PhoneNumber;
            var result = await _userManager.UpdateAsync(user);
            if (!result.Succeeded)
            {
                TempData["ErrorMessage"] = string.Join("; ", result.Errors.Select(e => e.Description));
                return RedirectToAction(nameof(Index));
            }
            await RefreshSessionAsync(user);
            if (User.IsInRole("SystemAdmin")) await HttpContext.RecordAuditAsync("UPDATE", user.Email ?? "Unknown", "Cập nhật hồ sơ cá nhân");
            TempData["SuccessMessage"] = "Hồ sơ của bạn đã được cập nhật thành công.";
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = "Thông tin đổi mật khẩu không hợp lệ.";
            return RedirectToAction(nameof(Index));
        }

        var user = await _userManager.GetUserAsync(User);
        if (user == null) return NotFound();

        var changePasswordResult = await _userManager.ChangePasswordAsync(user, model.CurrentPassword, model.NewPassword);
        if (!changePasswordResult.Succeeded)
        {
            foreach (var error in changePasswordResult.Errors)
            {
                TempData["ErrorMessage"] = error.Description;
            }
            return RedirectToAction(nameof(Index));
        }

        await RefreshSessionAsync(user);
        
        // Audit log if Admin
        if (User.IsInRole("SystemAdmin"))
        {
            await HttpContext.RecordAuditAsync("UPDATE", user.Email ?? "admin", "Đã đổi mật khẩu cá nhân", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");
        }
        
        TempData["SuccessMessage"] = "Đổi mật khẩu thành công.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> EnableAuthenticator()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return NotFound();

        await SetFarmerSidebarContextAsync(user);

        var unformattedKey = await _userManager.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrWhiteSpace(unformattedKey))
        {
            await _userManager.ResetAuthenticatorKeyAsync(user);
            unformattedKey = await _userManager.GetAuthenticatorKeyAsync(user);
            await RefreshSessionAsync(user);
        }
        if(unformattedKey == null) return NotFound();

        string email = user.Email ?? "";
        string authenticatorUri = GenerateQrCodeUri(email, unformattedKey);

        var model = new EnableAuthenticatorViewModel
        {
            SharedKey = FormatKey(unformattedKey),
            AuthenticatorUri = authenticatorUri
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EnableAuthenticator(EnableAuthenticatorViewModel model)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return NotFound();
        await SetFarmerSidebarContextAsync(user);

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var verificationCode = model.Code.Replace(" ", string.Empty).Replace("-", string.Empty);
        var is2faTokenValid = await _userManager.VerifyTwoFactorTokenAsync(
            user, _userManager.Options.Tokens.AuthenticatorTokenProvider, verificationCode);

        if (!is2faTokenValid)
        {
            ModelState.AddModelError("Code", "Mã xác thực không đúng. Vui lòng thử lại.");
            return View(model);
        }

        await _userManager.SetTwoFactorEnabledAsync(user, true);
        await RefreshSessionAsync(user);
        
        if (User.IsInRole("SystemAdmin"))
        {
            await HttpContext.RecordAuditAsync("UPDATE", user.Email ?? "admin", "Đã bật bảo mật 2 lớp (2FA)", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");
        }

        TempData["SuccessMessage"] = "Bảo mật 2 lớp (2FA) đã được kích hoạt thành công.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Disable2fa()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return NotFound();

        var disable2faResult = await _userManager.SetTwoFactorEnabledAsync(user, false);
        if (!disable2faResult.Succeeded)
        {
            TempData["ErrorMessage"] = "Có lỗi xảy ra khi tắt 2FA.";
            return RedirectToAction(nameof(Index));
        }

        await RefreshSessionAsync(user);

        if (User.IsInRole("SystemAdmin"))
        {
            await HttpContext.RecordAuditAsync("WARN", user.Email ?? "admin", "Đã tắt bảo mật 2 lớp (2FA)", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");
        }

        TempData["SuccessMessage"] = "Đã tắt bảo mật 2 lớp (2FA).";
        return RedirectToAction(nameof(Index));
    }

    private async Task RefreshSessionAsync(ApplicationUser user)
    {
        var auth = await HttpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        var response = await _authService.GenerateTokenForUserAsync(user,
            HttpContext.Connection.RemoteIpAddress?.ToString(), Request.Headers.UserAgent.ToString());
        var previousToken = User.FindFirstValue("refresh_token");
        if (!string.IsNullOrWhiteSpace(previousToken))
            await _authService.RevokeRefreshTokenAsync(user.Id, previousToken);
        await _signInManager.SignInWithClaimsAsync(user, auth.Properties ?? new AuthenticationProperties(),
            new[] { new Claim("access_token", response.AccessToken), new Claim("refresh_token", response.RefreshToken) });
    }

    private async Task SetFarmerSidebarContextAsync(ApplicationUser user)
    {
        if (!User.IsInRole("Farmer")) return;

        var garden = user.AssignedGardenId is int gardenId
            ? await _db.Gardens.AsNoTracking()
                .Where(g => g.Id == gardenId && !g.IsDeleted)
                .Select(g => new { g.Name, g.Location })
                .FirstOrDefaultAsync()
            : null;

        ViewBag.CurrentUserName = string.IsNullOrWhiteSpace(user.FullName) ? user.Email ?? "Người dùng" : user.FullName;
        ViewBag.CurrentUserRole = "Nông hộ";
        ViewBag.GardenName = garden?.Name ?? "Chưa được gán vườn";
        ViewBag.GardenLocation = garden?.Location ?? string.Empty;
    }

    private string FormatKey(string unformattedKey)
    {
        var result = new System.Text.StringBuilder();
        int currentPosition = 0;
        while (currentPosition + 4 < unformattedKey.Length)
        {
            result.Append(unformattedKey.AsSpan(currentPosition, 4)).Append(' ');
            currentPosition += 4;
        }
        if (currentPosition < unformattedKey.Length)
        {
            result.Append(unformattedKey.AsSpan(currentPosition));
        }
        return result.ToString().ToLowerInvariant();
    }

    private string GenerateQrCodeUri(string email, string unformattedKey)
    {
        return string.Format(
            AuthenticatorUriFormat,
            _urlEncoder.Encode("IGMS.System"),
            _urlEncoder.Encode(email),
            unformattedKey);
    }
}
