using System.Security.Claims;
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
    private readonly ILogger<AccountController> _logger;

    public AccountController(
        SignInManager<ApplicationUser> signInManager,
        UserManager<ApplicationUser> userManager,
        ILogger<AccountController> logger)
    {
        _signInManager = signInManager;
        _userManager = userManager;
        _logger = logger;
    }

    // ========================
    // GET: /Account/Login
    // ========================
    [HttpGet]
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null)
    {
        // If already authenticated, redirect to dashboard
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction("Index", "Dashboard");
        }

        return View(new LoginViewModel { ReturnUrl = returnUrl ?? Url.Action("Index", "Dashboard") });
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
            _logger.LogInformation("User {Email} logged in via Web Admin.", model.Email);
            return LocalRedirect(model.ReturnUrl ?? Url.Action("Index", "Dashboard")!);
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
}
