using IGMS.Domain.Common;

namespace IGMS.Domain.Entities;

/// <summary>
/// Represents a ginseng garden (farm site) in the system.
/// </summary>
public class Garden : BaseEntity
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Location { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public double? ElevationMeters { get; set; }
    public string? Description { get; set; }
    public string? MediaPath { get; set; }

    // Navigation properties
    public ICollection<Parcel> Parcels { get; set; } = new List<Parcel>();
    public ICollection<Device> Devices { get; set; } = new List<Device>();
    public ICollection<TelemetryLog> TelemetryLogs { get; set; } = new List<TelemetryLog>();
    public ICollection<AlertLog> AlertLogs { get; set; } = new List<AlertLog>();
    public ICollection<IrrigationCommandLog> IrrigationCommandLogs { get; set; } = new List<IrrigationCommandLog>();
    public ICollection<FarmingJournal> FarmingJournals { get; set; } = new List<FarmingJournal>();
    public ICollection<GardenManagerAssignment> ManagerAssignments { get; set; } = new List<GardenManagerAssignment>();
}
