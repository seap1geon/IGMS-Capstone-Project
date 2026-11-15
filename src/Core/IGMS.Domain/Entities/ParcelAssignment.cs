namespace IGMS.Domain.Entities;

public sealed class ParcelAssignment
{
    public long Id { get; set; }
    public int ParcelId { get; set; }
    public Parcel Parcel { get; set; } = null!;
    public string FarmerId { get; set; } = string.Empty;
    public ApplicationUser Farmer { get; set; } = null!;
    public string AssignedByUserId { get; set; } = string.Empty;
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public string? EndedByUserId { get; set; }
}
