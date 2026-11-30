using System.Security.Claims;
using IGMS.Application.DTOs.Auth;
using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace IGMS.WebApi.Controllers;

/// <summary>
/// Authentication controller handling login, registration, token refresh, logout, and password recovery.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[EnableRateLimiting("AuthRateLimit")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IEmailSender _emailSender;
    private readonly ILogger<AuthController> _logger;

    public AuthController(
        IAuthService authService,
        UserManager<ApplicationUser> userManager,
        IEmailSender emailSender,
        ILogger<AuthController> logger)
    {
        _authService = authService;
        _userManager = userManager;
        _emailSender = emailSender;
        _logger = logger;
    }

    /// <summary>
    /// Authenticates a user and returns JWT access + refresh tokens.
    /// </summary>
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login([FromBody] LoginRequestDto request)
    {
        try
        {
            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
            var deviceInfo = Request.Headers.UserAgent.ToString();
            var response = await _authService.LoginAsync(request, ipAddress, deviceInfo);
            _logger.LogInformation("[AUTH] Login success: {Email} from IP {IpAddress} (device: {DeviceInfo}).",
                request.Email, ipAddress, deviceInfo);
            return Ok(response);
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning("[AUTH] Login failed: {Email} from IP {IpAddress}. Reason: {Reason}.",
                request.Email, HttpContext.Connection.RemoteIpAddress?.ToString(), ex.Message);
            return Unauthorized(new { message = ex.Message });
        }
    }

    /// <summary>
    /// Registers a new user. Only SystemAdmin can create accounts.
    /// </summary>
    [HttpPost("register")]
    [Authorize(Roles = "SystemAdmin")]
    public async Task<IActionResult> Register([FromBody] RegisterUserDto request)
    {
        try
        {
            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
            var deviceInfo = Request.Headers.UserAgent.ToString();
            var response = await _authService.RegisterAsync(request, ipAddress, User.FindFirstValue(ClaimTypes.Email) ?? "SystemAdmin API");
            return CreatedAtAction(nameof(Login), response);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [HttpPost("invitations/{userId}/resend")]
    [Authorize(Roles = "SystemAdmin")]
    public async Task<IActionResult> ResendInvitation(string userId, [FromServices] IAccountInvitationService invitations)
    {
        try
        {
            return Ok(await invitations.ResendAsync(userId, User.FindFirstValue(ClaimTypes.Email) ?? "SystemAdmin API"));
        }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
    }

    /// <summary>
    /// Refreshes an expired access token using a valid refresh token.
    /// </summary>
    [HttpPost("refresh-token")]
    [AllowAnonymous]
    public async Task<IActionResult> RefreshToken([FromBody] RefreshTokenRequestDto request)
    {
        try
        {
            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
            var response = await _authService.RefreshTokenAsync(request, ipAddress);
            return Ok(response);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { message = ex.Message });
        }
    }

    /// <summary>
    /// Revokes the current user's refresh token (logout).
    /// </summary>
    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout([FromBody] LogoutRequestDto request)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
        {
            return Unauthorized();
        }

        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        await _authService.RevokeRefreshTokenAsync(userId, request.RefreshToken, ipAddress);
        _logger.LogInformation("[AUTH] User {UserId} logged out from API. IP: {IpAddress}.", userId, ipAddress);
        return Ok(new { message = "Đăng xuất thành công." });
    }

    /// <summary>
    /// Revokes all active refresh tokens for the current user across all devices.
    /// </summary>
    [HttpPost("revoke-all")]
    [Authorize]
    public async Task<IActionResult> RevokeAll()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
        {
            return Unauthorized();
        }

        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        await _authService.RevokeAllTokensAsync(userId, ipAddress);
        _logger.LogInformation("[AUTH] User {UserId} revoked all sessions from IP {IpAddress}.", userId, ipAddress);
        return Ok(new { message = "Đã đăng xuất khỏi tất cả thiết bị." });
    }

    /// <summary>
    /// Returns the current authenticated user's profile info.
    /// </summary>
    [HttpGet("me")]
    [Authorize]
    public IActionResult GetCurrentUser()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var email = User.FindFirstValue(ClaimTypes.Email);
        var fullName = User.FindFirstValue(ClaimTypes.Name);
        var roles = User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList();
        var gardenId = User.FindFirstValue("garden_id");

        return Ok(new UserInfoDto
        {
            Id = userId ?? string.Empty,
            Email = email ?? string.Empty,
            FullName = fullName ?? string.Empty,
            Roles = roles,
            AssignedGardenId = gardenId != null ? int.Parse(gardenId) : null
        });
    }

    /// <summary>
    /// Generates a password reset token and sends instructions to user's email.
    /// </summary>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequestDto request)
    {
        var user = await _userManager.FindByEmailAsync(request.Email);
        if (user != null && user.IsActive && !user.RequiresAccountActivation)
        {
            var token = await _userManager.GeneratePasswordResetTokenAsync(user);

            var emailBody = $@"
                <div style='font-family: Arial, sans-serif; line-height: 1.6; color: #333; max-width: 600px; margin: 0 auto; padding: 20px; border: 1px solid #e0e0e0; border-radius: 8px;'>
                    <h2 style='color: #2e7d32;'>Mã Đặt Lại Mật Khẩu - IGMS</h2>
                    <p>Xin chào <strong>{user.FullName}</strong>,</p>
                    <p>Mã token đặt lại mật khẩu cho tài khoản của bạn là:</p>
                    <p style='background-color: #f5f5f5; padding: 15px; border-radius: 4px; word-break: break-all; font-family: monospace; font-size: 14px;'>{token}</p>
                    <p>Vui lòng sao chép mã này vào ứng dụng để tiến hành cập nhật mật khẩu mới.</p>
                    <p>Nếu bạn không thực hiện yêu cầu này, vui lòng bỏ qua email.</p>
                </div>";

            try
            {
                await _emailSender.SendEmailAsync(user.Email!, "Mã đặt lại mật khẩu - IGMS", emailBody);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send reset email to {Email}.", request.Email);
            }
        }

        return Ok(new { message = "Nếu email đã được đăng ký, hướng dẫn đặt lại mật khẩu đã được gửi." });
    }

    /// <summary>
    /// Resets the user's password using the provided reset token.
    /// </summary>
    [HttpPost("reset-password")]
    [AllowAnonymous]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequestDto request)
    {
        var user = await _userManager.FindByEmailAsync(request.Email);
        if (user == null || !user.IsActive || user.RequiresAccountActivation)
        {
            return Ok(new { message = "Đặt lại mật khẩu thành công." });
        }

        var result = await _userManager.ResetPasswordAsync(user, request.Token, request.NewPassword);
        if (result.Succeeded)
        {
            await _authService.RevokeAllTokensAsync(user.Id);
            _logger.LogInformation("[AUTH] Password reset successful for {Email} via API. All sessions revoked.", user.Email);
            return Ok(new { message = "Đặt lại mật khẩu thành công." });
        }

        var errors = string.Join("; ", result.Errors.Select(e => e.Description));
        return BadRequest(new { message = errors });
    }
}
