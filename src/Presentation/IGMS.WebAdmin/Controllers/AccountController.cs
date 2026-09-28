using System.Security.Claims;
using System.Net.Http.Json;
using IGMS.Application.DTOs.Auth;
using IGMS.Domain.Entities;
using IGMS.WebAdmin.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace IGMS.WebAdmin.Controllers;

/// <summary>
/// Handles user authentication for the Web Admin portal.
/// Supports email/password login and Google OAuth 2.0.
/// </summary>
public class AccountController : Controller
{
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<AccountController> _logger;

    public AccountController(
        SignInManager<ApplicationUser> signInManager,
        UserManager<ApplicationUser> userManager,
        IHttpClientFactory httpClientFactory,
        ILogger<AccountController> logger)
    {
        _signInManager = signInManager;
        _userManager = userManager;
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
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var user = await _userManager.FindByEmailAsync(model.Email);
        if (user == null || !user.IsActive)
        {
            TempData["LoginError"] = "Invalid email or password.";
            return View(model);
        }

        var result = await _signInManager.PasswordSignInAsync(
            user,
            model.Password,
            isPersistent: model.RememberMe,
            lockoutOnFailure: true);

        if (result.Succeeded)
        {
            try
            {
                var apiClient = _httpClientFactory.CreateClient("IGMS.WebApi");
                using var apiResponse = await apiClient.PostAsJsonAsync("api/auth/login", new LoginRequestDto
                {
                    Email = model.Email,
                    Password = model.Password
                });

                if (!apiResponse.IsSuccessStatusCode)
                {
                    await _signInManager.SignOutAsync();
                    _logger.LogWarning("WebApi rejected login for {Email} with status {StatusCode}.", model.Email, apiResponse.StatusCode);
                    TempData["LoginError"] = "Không thể xác thực với WebAPI. Hãy kiểm tra tài khoản và thử lại.";
                    return View(model);
                }

                var authResponse = await apiResponse.Content.ReadFromJsonAsync<AuthResponseDto>();
                if (string.IsNullOrWhiteSpace(authResponse?.AccessToken))
                {
                    await _signInManager.SignOutAsync();
                    _logger.LogError("WebApi returned an empty access token for {Email}.", model.Email);
                    TempData["LoginError"] = "WebAPI không trả về access token. Hãy khởi động lại WebAPI.";
                    return View(model);
                }

                // Re-issue the Identity cookie with the JWT claim used by WebAdmin's API clients.
                await _signInManager.SignInWithClaimsAsync(
                    user,
                    model.RememberMe,
                    new[] { new Claim("access_token", authResponse.AccessToken) });
            }
            catch (HttpRequestException ex)
            {
                await _signInManager.SignOutAsync();
                _logger.LogError(ex, "Could not obtain a JWT from WebApi for {Email}.", model.Email);
                TempData["LoginError"] = "Không kết nối được WebAPI để lấy quyền truy cập dữ liệu. Hãy kiểm tra WebAPI.";
                return View(model);
            }

            _logger.LogInformation("User {Email} logged in via Web Admin.", model.Email);
            return LocalRedirect(await GetRoleLandingUrlAsync(user, model.ReturnUrl));
        }

        if (result.IsLockedOut)
        {
            TempData["LoginError"] = "Account is locked. Please try again later.";
            return View(model);
        }

        TempData["LoginError"] = "Invalid email or password.";
        return View(model);
    }

    // ========================
    // POST: /Account/Logout
    // ========================
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        _logger.LogInformation("User logged out from Web Admin.");
        return RedirectToAction("Login");
    }

    // ========================
    // GET: /Account/GoogleLogin
    // ========================
    [HttpGet]
    [AllowAnonymous]
    public IActionResult GoogleLogin(string? returnUrl = null)
    {
        var redirectUrl = Url.Action("GoogleCallback", "Account", new { returnUrl });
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
            return RedirectToAction("Login");
        }

        // Try to sign in with the external login
        var signInResult = await _signInManager.ExternalLoginSignInAsync(
            info.LoginProvider, info.ProviderKey, isPersistent: false, bypassTwoFactor: true);

        if (signInResult.Succeeded)
        {
            _logger.LogInformation("User logged in via Google OAuth.");
            return LocalRedirect(returnUrl ?? Url.Action("Index", "Dashboard")!);
        }

        // If the user doesn't have an account, check if email exists
        var email = info.Principal.FindFirstValue(ClaimTypes.Email);
        if (string.IsNullOrEmpty(email))
        {
            TempData["LoginError"] = "Unable to retrieve email from Google account.";
            return RedirectToAction("Login");
        }

        var user = await _userManager.FindByEmailAsync(email);
        if (user != null)
        {
            // Link the Google login to the existing account
            var addLoginResult = await _userManager.AddLoginAsync(user, info);
            if (addLoginResult.Succeeded)
            {
                await _signInManager.SignInAsync(user, isPersistent: false);
                _logger.LogInformation("Google account linked to existing user {Email}.", email);
                return LocalRedirect(returnUrl ?? Url.Action("Index", "Dashboard")!);
            }
        }

        // User doesn't exist — deny access (only pre-registered users can login)
        TempData["LoginError"] = "No account found for this Google email. Please contact your administrator.";
        return RedirectToAction("Login");
    }

    // ========================
    // GET: /Account/AccessDenied
    // ========================
    [HttpGet]
    public IActionResult AccessDenied()
    {
        return View();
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
