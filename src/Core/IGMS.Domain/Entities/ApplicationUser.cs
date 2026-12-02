using IGMS.Domain.Common;
using Microsoft.AspNetCore.Identity;

namespace IGMS.Domain.Entities;

/// <summary>
/// Application user entity extending ASP.NET Core Identity.
/// Represents system users (SystemAdmin, FarmManager, Farmer).
/// </summary>
public class ApplicationUser : IdentityUser
{
    public string FullName { get; set; } = string.Empty;

    /// <summary>
    /// Optional: The garden this user is assigned to (for FarmManager/Farmer roles).
    /// </summary>
    public int? AssignedGardenId { get; set; }

    public string? AvatarUrl { get; set; }
    public bool IsActive { get; set; } = true;
    // False by default preserves accounts created before invitation-based onboarding.
    public bool RequiresAccountActivation { get; set; }
    public string? InvitationTokenHash { get; set; }
    public DateTime? InvitationExpiresAt { get; set; }
    public DateTime? InvitationSentAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    /// <summary>
    /// Refresh token for JWT token renewal without re-authentication.
    /// </summary>
    public string? RefreshToken { get; set; }
    public DateTime? RefreshTokenExpiryTime { get; set; }

    // Navigation properties
    public Garden? AssignedGarden { get; set; }
    public ICollection<FarmingJournal> FarmingJournals { get; set; } = new List<FarmingJournal>();
    public ICollection<UserRefreshToken> RefreshTokens { get; set; } = new List<UserRefreshToken>();
}
