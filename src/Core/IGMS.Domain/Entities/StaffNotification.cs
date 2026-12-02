namespace IGMS.Domain.Entities;

/// <summary>
/// In-app notification for garden staff and manager assignment changes.
/// </summary>
public sealed class StaffNotification
{
    public long Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public int GardenId { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string Severity { get; set; } = "Info";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReadAt { get; set; }

    public ApplicationUser User { get; set; } = null!;
    public Garden Garden { get; set; } = null!;
}
