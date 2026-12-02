using IGMS.Domain.Common;

namespace IGMS.Domain.Entities;

/// <summary>
/// Represents a parcel (zone/plot) within a garden.
/// </summary>
public class Parcel : BaseEntity
{
    public int Id { get; set; }
    public int GardenId { get; set; }
    public string Name { get; set; } = string.Empty;
    public double? AreaSquareMeters { get; set; }
    public int? PlantCount { get; set; }
    public string? SoilType { get; set; }
    public string? Description { get; set; }
    public double IrrigationThreshold { get; set; } = 65;
    public string CultivationStatus { get; set; } = "Growing";
    /// <summary>Main (trồng chính) hoặc Nursery (vườn ươm). Xem IGMS.Domain.Ginseng.GinsengParcelTypes.</summary>
    public string ParcelType { get; set; } = "Main";
    /// <summary>Ngày trồng (giờ Việt Nam) để nhận biết giai đoạn "mới trồng".</summary>
    public DateTime? PlantedOn { get; set; }

    // Navigation properties
    public Garden Garden { get; set; } = null!;
    public ICollection<FarmingJournal> FarmingJournals { get; set; } = new List<FarmingJournal>();
    public ICollection<ParcelAssignment> Assignments { get; set; } = new List<ParcelAssignment>();
    public ICollection<Device> Devices { get; set; } = new List<Device>();
}
