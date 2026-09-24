using IGMS.Domain.Common;

namespace IGMS.Domain.Entities;

/// <summary>
/// Digital growth journal entry for botanical traceability.
/// Farmers record cultivation activities (fertilization, weeding, observations).
/// </summary>
public class FarmingJournal : BaseEntity
{
    public long Id { get; set; }
    public int GardenId { get; set; }
    public int? ParcelId { get; set; }

    /// <summary>
    /// The user (farmer) who created this journal entry.
    /// </summary>
    public string? UserId { get; set; }

    public DateTime EntryDate { get; set; }
    public string ActivityType { get; set; } = string.Empty; // Fertilization, Weeding, Observation, Harvest, Irrigation
    public string? Notes { get; set; }
    public string? PhotoUrl { get; set; }

    // Navigation properties
    public Garden Garden { get; set; } = null!;
    public Parcel? Parcel { get; set; }
    public ApplicationUser? User { get; set; }
}

