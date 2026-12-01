namespace IGMS.Domain.Entities;

/// <summary>
/// A mobile app installation registered to receive push notifications for a user.
/// </summary>
public sealed class PushDevice
{
    public long Id { get; set; }
    public string InstallationId { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string Platform { get; set; } = string.Empty;
    public string PushToken { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public bool IsActive { get; set; } = true;

    public ApplicationUser User { get; set; } = null!;
}
