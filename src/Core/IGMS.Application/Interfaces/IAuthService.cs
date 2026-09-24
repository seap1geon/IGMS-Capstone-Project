using IGMS.Application.DTOs.Auth;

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
    Task<AuthResponseDto> LoginAsync(LoginRequestDto request);

    /// <summary>
    /// Registers a new user with the specified role.
    /// </summary>
    Task<AuthResponseDto> RegisterAsync(RegisterUserDto request);

    /// <summary>
    /// Refreshes an expired access token using a valid refresh token.
    /// </summary>
    Task<AuthResponseDto> RefreshTokenAsync(RefreshTokenRequestDto request);

    /// <summary>
    /// Revokes the refresh token for a user (logout).
    /// </summary>
    Task RevokeRefreshTokenAsync(string userId);
}
