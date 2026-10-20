using System.Text.Json.Serialization;

namespace IGMS.Domain.Entities;

/// <summary>
/// Represents a refresh token issued to an authenticated user for session management.
/// Supports multiple concurrent devices, revocation, and token rotation.
/// </summary>
public class UserRefreshToken
{
    public int Id { get; set; }

    public string UserId { get; set; } = string.Empty;

    public string Token { get; set; } = string.Empty;

    public DateTime ExpiresAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public string? CreatedByIp { get; set; }

    public DateTime? RevokedAt { get; set; }

    public string? RevokedByIp { get; set; }

    public string? ReplacedByToken { get; set; }

    public string? DeviceInfo { get; set; }

    public bool IsExpired => DateTime.UtcNow >= ExpiresAt;

    public bool IsRevoked => RevokedAt != null;

    public bool IsActive => !IsRevoked && !IsExpired;

    // Navigation property
    [JsonIgnore]
    public ApplicationUser User { get; set; } = null!;
}
