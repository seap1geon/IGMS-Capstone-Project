using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using IGMS.Application.DTOs.Auth;
using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using IGMS.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace IGMS.Infrastructure.Services;

/// <summary>
/// Concrete implementation of IAuthService.
/// Handles JWT token generation, user authentication, registration, token refresh, and multi-device session management.
/// </summary>
public class AuthService : IAuthService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<ApplicationRole> _roleManager;
    private readonly IGMSDbContext _context;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        UserManager<ApplicationUser> userManager,
        RoleManager<ApplicationRole> roleManager,
        IGMSDbContext context,
        IConfiguration configuration,
        ILogger<AuthService> logger)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _context = context;
        _configuration = configuration;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<AuthResponseDto> LoginAsync(LoginRequestDto request, string? ipAddress = null, string? deviceInfo = null)
    {
        var user = await _userManager.FindByEmailAsync(request.Email);
        if (user == null || !user.IsActive)
        {
            throw new UnauthorizedAccessException("Invalid email or password.");
        }

        if (await _userManager.IsLockedOutAsync(user))
            throw new UnauthorizedAccessException("Account is locked. Please try again later.");

        var isPasswordValid = await _userManager.CheckPasswordAsync(user, request.Password);
        if (!isPasswordValid)
        {
            await _userManager.AccessFailedAsync(user);
            throw new UnauthorizedAccessException("Invalid email or password.");
        }

        if (await _userManager.GetTwoFactorEnabledAsync(user))
        {
            var code = request.TwoFactorCode?.Replace(" ", "").Replace("-", "");
            if (string.IsNullOrWhiteSpace(code) || !await _userManager.VerifyTwoFactorTokenAsync(
                    user, _userManager.Options.Tokens.AuthenticatorTokenProvider, code))
            {
                await _userManager.AccessFailedAsync(user);
                throw new UnauthorizedAccessException("A valid two-factor authentication code is required.");
            }
        }

        await _userManager.ResetAccessFailedCountAsync(user);

        _logger.LogInformation("User {Email} logged in successfully.", user.Email);
        return await GenerateAuthResponseAsync(user, ipAddress, deviceInfo);
    }

    /// <inheritdoc />
    public async Task<AuthResponseDto> RegisterAsync(RegisterUserDto request, string? ipAddress = null, string? deviceInfo = null)
    {
        // Validate role exists
        var validRoles = new[] { "SystemAdmin", "FarmManager", "Farmer" };
        if (!validRoles.Contains(request.Role))
        {
            throw new ArgumentException($"Invalid role: {request.Role}. Valid roles are: {string.Join(", ", validRoles)}");
        }

        // Check if user already exists
        var existingUser = await _userManager.FindByEmailAsync(request.Email);
        if (existingUser != null)
        {
            throw new InvalidOperationException($"User with email '{request.Email}' already exists.");
        }

        var user = new ApplicationUser
        {
            UserName = request.Email,
            Email = request.Email,
            FullName = request.FullName,
            AssignedGardenId = request.AssignedGardenId,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        var result = await _userManager.CreateAsync(user, request.Password);
        if (!result.Succeeded)
        {
            var errors = string.Join("; ", result.Errors.Select(e => e.Description));
            throw new InvalidOperationException($"User creation failed: {errors}");
        }

        // Assign role
        await _userManager.AddToRoleAsync(user, request.Role);

        _logger.LogInformation("User {Email} registered with role {Role}.", user.Email, request.Role);
        return await GenerateAuthResponseAsync(user, ipAddress, deviceInfo);
    }

    /// <inheritdoc />
    public async Task<AuthResponseDto> RefreshTokenAsync(RefreshTokenRequestDto request, string? ipAddress = null)
    {
        // Extract claims from the expired access token
        var principal = GetPrincipalFromExpiredToken(request.AccessToken);
        if (principal == null)
        {
            throw new UnauthorizedAccessException("Invalid access token.");
        }

        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
        {
            throw new UnauthorizedAccessException("Invalid access token.");
        }

        var user = await _userManager.FindByIdAsync(userId);
        if (user == null || !user.IsActive || principal.FindFirstValue("security_stamp") != user.SecurityStamp)
        {
            throw new UnauthorizedAccessException("User not found or inactive.");
        }

        // Check token in UserRefreshTokens table
        var existingToken = await _context.UserRefreshTokens
            .FirstOrDefaultAsync(t => t.Token == request.RefreshToken && t.UserId == user.Id);

        // Reuse detection: Token exists but is already revoked -> potential token compromise
        if (existingToken != null && existingToken.IsRevoked)
        {
            _logger.LogWarning("Token reuse detected for user {UserId}! Revoking all active tokens.", user.Id);
            await RevokeAllTokensAsync(user.Id, ipAddress);
            throw new UnauthorizedAccessException("Suspicious activity detected. All sessions have been revoked. Please log in again.");
        }

        // Fallback check against user.RefreshToken for backwards compatibility with legacy tokens
        var isLegacyTokenMatch = user.RefreshToken == request.RefreshToken &&
                                 user.RefreshTokenExpiryTime > DateTime.UtcNow;

        if ((existingToken == null || !existingToken.IsActive) && !isLegacyTokenMatch)
        {
            throw new UnauthorizedAccessException("Invalid or expired refresh token.");
        }

        var roles = await _userManager.GetRolesAsync(user);
        var accessToken = GenerateAccessToken(user, roles);
        var newRefreshToken = GenerateRefreshToken();

        var expireMinutes = int.Parse(_configuration["Jwt:ExpireMinutes"] ?? "60");
        var refreshTokenDays = int.Parse(_configuration["Jwt:RefreshTokenExpiryDays"] ?? "7");
        var expiration = DateTime.UtcNow.AddMinutes(expireMinutes);
        var tokenExpiry = DateTime.UtcNow.AddDays(refreshTokenDays);

        if (existingToken != null)
        {
            // Revoke old token and link to replacement
            existingToken.RevokedAt = DateTime.UtcNow;
            existingToken.RevokedByIp = ipAddress;
            existingToken.ReplacedByToken = newRefreshToken;

            // Add rotated new token
            var newTokenEntity = new UserRefreshToken
            {
                UserId = user.Id,
                Token = newRefreshToken,
                ExpiresAt = tokenExpiry,
                CreatedAt = DateTime.UtcNow,
                CreatedByIp = ipAddress,
                DeviceInfo = existingToken.DeviceInfo
            };
            _context.UserRefreshTokens.Add(newTokenEntity);
        }
        else
        {
            // Upgrade legacy token to UserRefreshToken entry
            var newTokenEntity = new UserRefreshToken
            {
                UserId = user.Id,
                Token = newRefreshToken,
                ExpiresAt = tokenExpiry,
                CreatedAt = DateTime.UtcNow,
                CreatedByIp = ipAddress,
                DeviceInfo = "Migrated Session"
            };
            _context.UserRefreshTokens.Add(newTokenEntity);
        }

        // Keep user entity fields in sync for legacy compatibility
        user.RefreshToken = newRefreshToken;
        user.RefreshTokenExpiryTime = tokenExpiry;
        await _userManager.UpdateAsync(user);
        await _context.SaveChangesAsync();

        _logger.LogInformation("Token refreshed for user {Email}.", user.Email);

        return new AuthResponseDto
        {
            AccessToken = accessToken,
            RefreshToken = newRefreshToken,
            AccessTokenExpiration = expiration,
            User = new UserInfoDto
            {
                Id = user.Id,
                Email = user.Email!,
                FullName = user.FullName,
                Roles = roles,
                AssignedGardenId = user.AssignedGardenId
            }
        };
    }

    /// <inheritdoc />
    public async Task RevokeRefreshTokenAsync(string userId, string? token = null, string? ipAddress = null)
    {
        if (!string.IsNullOrEmpty(token))
        {
            var tokenEntity = await _context.UserRefreshTokens
                .FirstOrDefaultAsync(t => t.Token == token && t.UserId == userId && t.RevokedAt == null);

            if (tokenEntity != null)
            {
                tokenEntity.RevokedAt = DateTime.UtcNow;
                tokenEntity.RevokedByIp = ipAddress;
                await _context.SaveChangesAsync();
            }
        }
        else
        {
            await RevokeAllTokensAsync(userId, ipAddress);
        }

        var user = await _userManager.FindByIdAsync(userId);
        if (user != null)
        {
            user.RefreshToken = null;
            user.RefreshTokenExpiryTime = null;
            await _userManager.UpdateAsync(user);
        }

        _logger.LogInformation("Refresh token(s) revoked for user {UserId}.", userId);
    }

    /// <inheritdoc />
    public async Task RevokeAllTokensAsync(string userId, string? ipAddress = null)
    {
        var activeTokens = await _context.UserRefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ToListAsync();

        foreach (var t in activeTokens)
        {
            t.RevokedAt = DateTime.UtcNow;
            t.RevokedByIp = ipAddress;
        }

        var user = await _userManager.FindByIdAsync(userId);
        if (user != null)
        {
            user.RefreshToken = null;
            user.RefreshTokenExpiryTime = null;
            await _userManager.UpdateAsync(user);
        }

        await _context.SaveChangesAsync();
        _logger.LogInformation("All tokens revoked for user {UserId}.", userId);
    }

    /// <inheritdoc />
    public async Task<AuthResponseDto> GenerateTokenForUserAsync(ApplicationUser user, string? ipAddress = null, string? deviceInfo = null)
    {
        return await GenerateAuthResponseAsync(user, ipAddress, deviceInfo);
    }

    #region Private Helpers

    /// <summary>
    /// Generates JWT access token, refresh token, and stores it in UserRefreshTokens.
    /// </summary>
    private async Task<AuthResponseDto> GenerateAuthResponseAsync(ApplicationUser user, string? ipAddress = null, string? deviceInfo = null)
    {
        var roles = await _userManager.GetRolesAsync(user);
        var accessToken = GenerateAccessToken(user, roles);
        var refreshToken = GenerateRefreshToken();

        // Parse expiration from config
        var expireMinutes = int.Parse(_configuration["Jwt:ExpireMinutes"] ?? "60");
        var refreshTokenDays = int.Parse(_configuration["Jwt:RefreshTokenExpiryDays"] ?? "7");
        var expiration = DateTime.UtcNow.AddMinutes(expireMinutes);
        var tokenExpiry = DateTime.UtcNow.AddDays(refreshTokenDays);

        // Save refresh token entity to database
        var refreshTokenEntity = new UserRefreshToken
        {
            UserId = user.Id,
            Token = refreshToken,
            ExpiresAt = tokenExpiry,
            CreatedAt = DateTime.UtcNow,
            CreatedByIp = ipAddress,
            DeviceInfo = deviceInfo
        };

        _context.UserRefreshTokens.Add(refreshTokenEntity);

        // Keep legacy fields in sync
        user.RefreshToken = refreshToken;
        user.RefreshTokenExpiryTime = tokenExpiry;
        await _userManager.UpdateAsync(user);
        await _context.SaveChangesAsync();

        return new AuthResponseDto
        {
            AccessToken = accessToken,
            RefreshToken = refreshToken,
            AccessTokenExpiration = expiration,
            User = new UserInfoDto
            {
                Id = user.Id,
                Email = user.Email!,
                FullName = user.FullName,
                Roles = roles,
                AssignedGardenId = user.AssignedGardenId
            }
        };
    }

    /// <summary>
    /// Generates a JWT access token with user claims and roles.
    /// </summary>
    private string GenerateAccessToken(ApplicationUser user, IList<string> roles)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_configuration["Jwt:Key"]!));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var expireMinutes = int.Parse(_configuration["Jwt:ExpireMinutes"] ?? "60");

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id),
            new("security_stamp", user.SecurityStamp ?? string.Empty),
            new(ClaimTypes.Email, user.Email!),
            new(ClaimTypes.Name, user.FullName),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        };

        // Add role claims
        foreach (var role in roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        // Add garden claim if assigned
        if (user.AssignedGardenId.HasValue)
        {
            claims.Add(new Claim("garden_id", user.AssignedGardenId.Value.ToString()));
        }

        var token = new JwtSecurityToken(
            issuer: _configuration["Jwt:Issuer"],
            audience: _configuration["Jwt:Audience"],
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(expireMinutes),
            signingCredentials: credentials
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    /// <summary>
    /// Generates a cryptographically secure random refresh token.
    /// </summary>
    private static string GenerateRefreshToken()
    {
        var randomBytes = new byte[64];
        using var rng = RandomNumberGenerator.Create();
        rng.GetBytes(randomBytes);
        return Convert.ToBase64String(randomBytes);
    }

    /// <summary>
    /// Extracts ClaimsPrincipal from an expired JWT token (ignores lifetime validation).
    /// Used during token refresh to identify the user.
    /// </summary>
    private ClaimsPrincipal? GetPrincipalFromExpiredToken(string token)
    {
        var tokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateIssuerSigningKey = true,
            ValidateLifetime = false, // We intentionally accept expired tokens here
            ValidIssuer = _configuration["Jwt:Issuer"],
            ValidAudience = _configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_configuration["Jwt:Key"]!))
        };

        var tokenHandler = new JwtSecurityTokenHandler();
        try
        {
            var principal = tokenHandler.ValidateToken(token, tokenValidationParameters, out var securityToken);

            if (securityToken is not JwtSecurityToken jwtSecurityToken ||
                !jwtSecurityToken.Header.Alg.Equals(SecurityAlgorithms.HmacSha256, StringComparison.InvariantCultureIgnoreCase))
            {
                return null;
            }

            return principal;
        }
        catch
        {
            return null;
        }
    }

    #endregion
}
