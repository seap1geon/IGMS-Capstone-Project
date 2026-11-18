using System.Security.Claims;
using IGMS.Application.DTOs.Auth;
using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using IGMS.WebAdmin.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace IGMS.WebAdmin.Controllers;

/// <summary>
/// Handles user authentication for the Web Admin portal.
/// Supports email/password login, 2FA, and Google OAuth 2.0.
/// </summary>
public class AccountController : Controller
{
    private const string InvalidCredentialsMessage =
        "Không thể đăng nhập. Hãy kiểm tra email và mật khẩu. Nếu đã thử nhiều lần, vui lòng đợi vài phút rồi thử lại.";

    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IAuthService _authService;
    private readonly IEmailSender _emailSender;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<AccountController> _logger;

    public AccountController(
        SignInManager<ApplicationUser> signInManager,
        UserManager<ApplicationUser> userManager,
        IAuthService authService,
        IEmailSender emailSender,
        IHttpClientFactory httpClientFactory,
        ILogger<AccountController> logger)
    {
        _signInManager = signInManager;
        _userManager = userManager;
        _authService = authService;
        _emailSender = emailSender;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    // ========================
    // GET: /Account/Login
    // ========================
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            var signedInUser = await _userManager.GetUserAsync(User);
            if (signedInUser != null)
            {
                return LocalRedirect(await GetRoleLandingUrlAsync(signedInUser));
            }

            return RedirectToAction("Index", "Dashboard");
        }

        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    // ========================
    // POST: /Account/Login
    // ========================
    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("AuthRateLimit")]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return LoginFailure(model, "Vui lòng kiểm tra thông tin đăng nhập.", StatusCodes.Status400BadRequest);
        }

        var user = await _userManager.FindByEmailAsync(model.Email);
        if (user == null || !user.IsActive || user.RequiresAccountActivation)
        {
            return LoginFailure(model, InvalidCredentialsMessage);
        }

        var result = await _signInManager.PasswordSignInAsync(
            user,
            model.Password,
            isPersistent: model.RememberMe,
            lockoutOnFailure: true);

        if (result.RequiresTwoFactor)
        {
            return LoginRedirect(Url.Action(nameof(LoginWith2fa),
                new { returnUrl = model.ReturnUrl, rememberMe = model.RememberMe })!);
        }

        if (result.Succeeded)
        {
            try
            {
                await SignInUserWithJwtAsync(user, model.RememberMe);
            }
            catch (Exception ex)
            {
                await _signInManager.SignOutAsync();
                _logger.LogError(ex, "Could not generate JWT token for {Email}.", model.Email);
                return LoginFailure(model, "Đăng nhập đang gián đoạn. Vui lòng thử lại.",
                    StatusCodes.Status503ServiceUnavailable);
            }

            await HttpContext.RecordAuditAsync("AUTH", model.Email, "Đăng nhập thành công vào Web Admin", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");
            _logger.LogInformation("User {Email} logged in via Web Admin.", model.Email);
            return LoginRedirect(await GetRoleLandingUrlAsync(user, model.ReturnUrl));
        }

        if (result.IsLockedOut)
        {
            await HttpContext.RecordAuditAsync("WARN", model.Email, "Tài khoản bị khóa do đăng nhập sai nhiều lần", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");
        }

        return LoginFailure(model, InvalidCredentialsMessage);
    }

    private bool WantsLoginJson => Request.Headers.Accept.Contains("application/json");

    private IActionResult LoginFailure(LoginViewModel model, string message, int status = StatusCodes.Status401Unauthorized)
    {
        if (WantsLoginJson)
            return StatusCode(status, new { message });

        ModelState.AddModelError(string.Empty, message);
        return View(model);
    }

    private IActionResult LoginRedirect(string url)
        => WantsLoginJson ? Json(new { redirectUrl = Url.Content(url) }) : LocalRedirect(url);

    // ========================
    // GET: /Account/LoginWith2fa
    // ========================
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> LoginWith2fa(bool rememberMe, string? returnUrl = null)
    {
        var user = await _signInManager.GetTwoFactorAuthenticationUserAsync();
        if (user == null)
        {
            return RedirectToAction(nameof(Login));
        }

        return View(new LoginWith2faViewModel
        {
            ReturnUrl = returnUrl,
            RememberMe = rememberMe
        });
    }

    // ========================
    // POST: /Account/LoginWith2fa
    // ========================
    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("AuthRateLimit")]
    public async Task<IActionResult> LoginWith2fa(LoginWith2faViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var user = await _signInManager.GetTwoFactorAuthenticationUserAsync();
        if (user == null)
        {
            TempData["LoginError"] = "Phiên xác thực đã hết hạn. Vui lòng đăng nhập lại.";
            return RedirectToAction(nameof(Login));
        }

        if (!user.IsActive || user.RequiresAccountActivation)
        {
            await _signInManager.SignOutAsync();
            TempData["LoginError"] = "Tài khoản chưa được kích hoạt hoặc đã bị khóa.";
            return RedirectToAction(nameof(Login));
        }

        var authenticatorCode = model.TwoFactorCode.Replace(" ", string.Empty).Replace("-", string.Empty);
        var result = await _signInManager.TwoFactorAuthenticatorSignInAsync(
            authenticatorCode, model.RememberMe, model.RememberMachine);

        if (result.Succeeded)
        {
            try
            {
                await SignInUserWithJwtAsync(user, model.RememberMe);
            }
            catch (Exception ex)
            {
                await _signInManager.SignOutAsync();
                _logger.LogError(ex, "Could not generate JWT token during 2FA login for {Email}.", user.Email);
                TempData["LoginError"] = "Không thể tạo mã xác thực quyền truy cập. Vui lòng thử lại.";
                return RedirectToAction(nameof(Login));
            }

            await HttpContext.RecordAuditAsync("AUTH", user.Email ?? "user", "Đăng nhập thành công bằng xác thực hai yếu tố (2FA) vào Web Admin", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");
            _logger.LogInformation("User {Email} logged in with 2FA via Web Admin.", user.Email);
            return LocalRedirect(await GetRoleLandingUrlAsync(user, model.ReturnUrl));
        }

        if (result.IsLockedOut)
        {
            await HttpContext.RecordAuditAsync("WARN", user.Email ?? "user", "Tài khoản bị khóa do nhập sai mã 2FA nhiều lần", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");
            _logger.LogWarning("User {Email} account locked out during 2FA.", user.Email);
            TempData["LoginError"] = "Tài khoản của bạn đã bị khóa do nhập sai nhiều lần. Vui lòng thử lại sau.";
            return RedirectToAction(nameof(Login));
        }

        // 2FA code invalid
        await HttpContext.RecordAuditAsync("WARN", user.Email ?? "user", "Nhập sai mã xác thực 2FA", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");

        ModelState.AddModelError(nameof(model.TwoFactorCode), "Mã xác thực không hợp lệ. Vui lòng thử lại.");
        return View(model);
    }

    // ========================
    // POST: /Account/Logout
    // ========================
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user != null)
        {
            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
            var refreshToken = User.FindFirst("refresh_token")?.Value;
            if (!string.IsNullOrWhiteSpace(refreshToken))
                await _authService.RevokeRefreshTokenAsync(user.Id, refreshToken, ipAddress);
            await HttpContext.RecordAuditAsync("AUTH", user.Email ?? "user", "Đăng xuất khỏi Web Admin", ipAddress ?? "127.0.0.1");
        }

        await _signInManager.SignOutAsync();
        _logger.LogInformation("User logged out from Web Admin.");
        return RedirectToAction(nameof(Login));
    }

    // ========================
    // GET: /Account/GoogleLogin
    // ========================
    [HttpGet]
    [AllowAnonymous]
    public IActionResult GoogleLogin(string? returnUrl = null)
    {
        var redirectUrl = Url.Action(nameof(GoogleCallback), "Account", new { returnUrl });
        var properties = _signInManager.ConfigureExternalAuthenticationProperties(GoogleDefaults.AuthenticationScheme, redirectUrl);
        return Challenge(properties, GoogleDefaults.AuthenticationScheme);
    }

    // ========================
    // GET: /Account/GoogleCallback
    // ========================
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> GoogleCallback(string? returnUrl = null)
    {
        var info = await _signInManager.GetExternalLoginInfoAsync();
        if (info == null)
        {
            TempData["LoginError"] = "Error loading Google login information.";
            return RedirectToAction(nameof(Login));
        }

        var email = info.Principal.FindFirstValue(ClaimTypes.Email);
        if (string.IsNullOrEmpty(email))
        {
            TempData["LoginError"] = "Unable to retrieve email from Google account.";
            return RedirectToAction(nameof(Login));
        }

        var user = await _userManager.FindByEmailAsync(email);
        if (user == null || !user.IsActive || user.RequiresAccountActivation)
        {
            TempData["LoginError"] = "No active account found for this Google email. Please contact your administrator.";
            return RedirectToAction(nameof(Login));
        }

        // Try to sign in with the external login
        var signInResult = await _signInManager.ExternalLoginSignInAsync(
            info.LoginProvider, info.ProviderKey, isPersistent: false, bypassTwoFactor: false);

        if (signInResult.RequiresTwoFactor)
        {
            return RedirectToAction(nameof(LoginWith2fa), new { returnUrl = returnUrl, rememberMe = false });
        }

        if (signInResult.Succeeded)
        {
            await SignInUserWithJwtAsync(user, isPersistent: false);
            await HttpContext.RecordAuditAsync("AUTH", email, "Đăng nhập thành công qua Google OAuth vào Web Admin", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");
            _logger.LogInformation("User {Email} logged in via Google OAuth.", email);
            return LocalRedirect(await GetRoleLandingUrlAsync(user, returnUrl));
        }

        if (signInResult.IsLockedOut || signInResult.IsNotAllowed)
        {
            TempData["LoginError"] = "Tài khoản chưa được phép đăng nhập hoặc đang bị khóa.";
            return RedirectToAction(nameof(Login));
        }

        // If not already linked, link it now
        var addLoginResult = await _userManager.AddLoginAsync(user, info);
        if (addLoginResult.Succeeded)
        {
            var linkedResult = await _signInManager.ExternalLoginSignInAsync(
                info.LoginProvider, info.ProviderKey, isPersistent: false, bypassTwoFactor: false);
            if (linkedResult.RequiresTwoFactor)
                return RedirectToAction(nameof(LoginWith2fa), new { returnUrl, rememberMe = false });
            if (!linkedResult.Succeeded)
            {
                TempData["LoginError"] = "Không thể đăng nhập tài khoản Google này.";
                return RedirectToAction(nameof(Login));
            }
            await SignInUserWithJwtAsync(user, isPersistent: false);
            await HttpContext.RecordAuditAsync("AUTH", email, "Liên kết tài khoản Google và đăng nhập thành công vào Web Admin", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");
            _logger.LogInformation("Google account linked to existing user {Email}.", email);
            return LocalRedirect(await GetRoleLandingUrlAsync(user, returnUrl));
        }

        TempData["LoginError"] = "Không thể liên kết tài khoản Google. Vui lòng thử lại.";
        return RedirectToAction(nameof(Login));
    }

    private async Task SignInUserWithJwtAsync(ApplicationUser user, bool isPersistent)
    {
        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        var deviceInfo = Request.Headers.UserAgent.ToString();
        var authResponse = await _authService.GenerateTokenForUserAsync(user, ipAddress, deviceInfo);
        await _signInManager.SignInWithClaimsAsync(
            user,
            isPersistent,
            new[] { new Claim("access_token", authResponse.AccessToken), new Claim("refresh_token", authResponse.RefreshToken) });
    }

    // ========================
    // GET: /Account/AccessDenied
    // ========================
    [HttpGet]
    public IActionResult AccessDenied()
    {
        return View();
    }

    // ========================
    // GET: /Account/ForgotPassword
    // ========================
    [HttpGet]
    [AllowAnonymous]
    public IActionResult ForgotPassword()
    {
        return View(new ForgotPasswordViewModel());
    }

    // ========================
    // POST: /Account/ForgotPassword
    // ========================
    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("AuthRateLimit")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var user = await _userManager.FindByEmailAsync(model.Email);
        if (user != null && user.IsActive && !user.RequiresAccountActivation)
        {
            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var resetLink = Url.Action(nameof(ResetPassword), "Account", new { token, email = user.Email }, Request.Scheme);

            var emailBody = $@"
                <div style='font-family: Arial, sans-serif; line-height: 1.6; color: #333; max-width: 600px; margin: 0 auto; padding: 20px; border: 1px solid #e0e0e0; border-radius: 8px;'>
                    <h2 style='color: #2e7d32;'>Yêu Cầu Đặt Lại Mật Khẩu - IGMS</h2>
                    <p>Xin chào <strong>{user.FullName}</strong>,</p>
                    <p>Hệ thống nhận được yêu cầu đặt lại mật khẩu cho tài khoản liên kết với địa chỉ email này.</p>
                    <p style='text-align: center; margin: 30px 0;'>
                        <a href='{resetLink}' style='background-color: #2e7d32; color: #ffffff; padding: 12px 24px; text-decoration: none; border-radius: 5px; font-weight: bold; display: inline-block;'>Đặt Lại Mật Khẩu</a>
                    </p>
                    <p>Nếu bạn không thực hiện yêu cầu này, vui lòng bỏ qua email. Mật khẩu của bạn sẽ không thay đổi.</p>
                    <hr style='border: none; border-top: 1px solid #eee; margin: 20px 0;' />
                    <p style='font-size: 12px; color: #888;'>Hệ Thống Quản Lý Trồng Sâm Ngọc Linh (IGMS)</p>
                </div>";

            try
            {
                await _emailSender.SendEmailAsync(user.Email!, "Khôi phục mật khẩu - IGMS", emailBody);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send password reset email to {Email}.", model.Email);
            }
        }

        ViewBag.Message = "Nếu email tồn tại trong hệ thống, hướng dẫn đặt lại mật khẩu đã được gửi tới hòm thư của bạn.";
        return View("ForgotPasswordConfirmation");
    }

    // ========================
    // GET: /Account/ResetPassword
    // ========================
    [HttpGet]
    [AllowAnonymous]
    public IActionResult ResetPassword(string? token = null, string? email = null)
    {
        if (string.IsNullOrEmpty(token))
        {
            TempData["LoginError"] = "Mã xác thực đặt lại mật khẩu không hợp lệ hoặc đã hết hạn.";
            return RedirectToAction(nameof(Login));
        }

        return View(new ResetPasswordViewModel
        {
            Token = token,
            Email = email ?? string.Empty
        });
    }

    // ========================
    // POST: /Account/ResetPassword
    // ========================
    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("AuthRateLimit")]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var user = await _userManager.FindByEmailAsync(model.Email);
        if (user == null || !user.IsActive || user.RequiresAccountActivation)
        {
            TempData["SuccessMessage"] = "Mật khẩu đã được đặt lại thành công. Vui lòng đăng nhập với mật khẩu mới.";
            return RedirectToAction(nameof(Login));
        }

        var result = await _userManager.ResetPasswordAsync(user, model.Token, model.Password);
        if (result.Succeeded)
        {
            // Revoke all active sessions across all devices for security
            await _authService.RevokeAllTokensAsync(user.Id);

            await HttpContext.RecordAuditAsync("AUTH", user.Email ?? "user", "Đặt lại mật khẩu thành công, tất cả phiên làm việc đã bị thu hồi", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");
            _logger.LogInformation("Password reset successfully for user {Email}.", user.Email);
            TempData["SuccessMessage"] = "Mật khẩu đã được đặt lại thành công. Vui lòng đăng nhập với mật khẩu mới.";
            return RedirectToAction(nameof(Login));
        }

        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error.Description);
        }

        return View(model);
    }

    private async Task<string> GetRoleLandingUrlAsync(ApplicationUser user, string? returnUrl = null)
    {
        if (await _userManager.IsInRoleAsync(user, "FarmManager"))
        {
            if (IsLocalReturnUrlInArea(returnUrl, "FarmManager"))
            {
                return returnUrl!;
            }

            return Url.Action("Index", "FarmManager") ?? "/FarmManager";
        }

        if (await _userManager.IsInRoleAsync(user, "Farmer"))
        {
            if (IsLocalReturnUrlInArea(returnUrl, "Farmer"))
            {
                return returnUrl!;
            }

            return Url.Action("Index", "Farmer") ?? "/Farmer";
        }

        if (await _userManager.IsInRoleAsync(user, "SystemAdmin"))
        {
            if (IsLocalReturnUrlInArea(returnUrl, "Dashboard"))
            {
                return returnUrl!;
            }

            return Url.Action("Index", "Dashboard") ?? "/Dashboard";
        }

        return Url.Action("Index", "Dashboard") ?? "/Dashboard";
    }

    private bool IsLocalReturnUrlInArea(string? returnUrl, string controller)
    {
        if (!Url.IsLocalUrl(returnUrl))
        {
            return false;
        }

        var path = returnUrl!.TrimStart('/');
        return path.Equals(controller, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(controller + "/", StringComparison.OrdinalIgnoreCase);
    }
}
