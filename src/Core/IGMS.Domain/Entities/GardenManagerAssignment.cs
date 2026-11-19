namespace IGMS.Domain.Entities;

/// <summary>
/// A FarmManager's responsibility for a garden. A garden can have several managers and a manager can
/// manage several gardens. The assignment is active while <see cref="EndedAt"/> is null; ending it removes
/// the garden from the manager's workspace, including gardens the manager created.
/// </summary>
public sealed class GardenManagerAssignment
{
    /// <summary>Assigned by a SystemAdmin.</summary>
    public const string SourceAdmin = "Admin";

    /// <summary>Created automatically when the FarmManager created the garden.</summary>
    public const string SourceCreated = "Created";

    public long Id { get; set; }
    public int GardenId { get; set; }
    public Garden Garden { get; set; } = null!;
    public string ManagerUserId { get; set; } = string.Empty;
    public ApplicationUser Manager { get; set; } = null!;
    public string Source { get; set; } = SourceAdmin;
    public string AssignedByUserId { get; set; } = string.Empty;
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public string? EndedByUserId { get; set; }
}
