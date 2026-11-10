using IGMS.Application.DTOs.Auth;
using IGMS.Domain.Entities;

namespace IGMS.Application.Interfaces;

/// <summary>
/// Authentication service interface.
/// Defines contracts for login, registration, token refresh, and user management.
/// </summary>
public interface IAuthService
{
    /// <summary>
    /// Authenticates a user with email and password, returns JWT tokens.
    /// </summary>
    Task<AuthResponseDto> LoginAsync(LoginRequestDto request, string? ipAddress = null, string? deviceInfo = null);

    /// <summary>
    /// Creates a pending account and emails an invitation; no login tokens are issued.
    /// </summary>
    Task<InvitationResponseDto> RegisterAsync(RegisterUserDto request, string? ipAddress = null, string? deviceInfo = null);

    /// <summary>
    /// Refreshes an expired access token using a valid refresh token with token rotation.
    /// </summary>
    Task<AuthResponseDto> RefreshTokenAsync(RefreshTokenRequestDto request, string? ipAddress = null);

    /// <summary>
    /// Revokes a specific refresh token or the user's latest token (logout).
    /// </summary>
    Task RevokeRefreshTokenAsync(string userId, string? token = null, string? ipAddress = null);

    /// <summary>
    /// Revokes all active refresh tokens for a user across all devices.
    /// </summary>
    Task RevokeAllTokensAsync(string userId, string? ipAddress = null);

    /// <summary>
    /// Generates JWT access token and refresh token directly for an already authenticated user.
    /// </summary>
    /// <summary>Renews API access for a validated server-side session without rotating refresh credentials.</summary>
    Task<string> GenerateAccessTokenForUserAsync(ApplicationUser user);

    Task<AuthResponseDto> GenerateTokenForUserAsync(ApplicationUser user, string? ipAddress = null, string? deviceInfo = null);
}

