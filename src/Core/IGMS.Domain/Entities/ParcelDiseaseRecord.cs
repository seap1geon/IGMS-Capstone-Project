namespace IGMS.Domain.Entities;

/// <summary>
/// Sổ theo dõi bệnh hại của lô (mục 7.2 Hướng dẫn GACP-WHO): ngày, bệnh, mức độ, biện pháp, người thực hiện.
/// </summary>
public sealed class ParcelDiseaseRecord
{
    public long Id { get; set; }
    public int ParcelId { get; set; }
    public Parcel Parcel { get; set; } = null!;
    /// <summary>Xem <c>IGMS.Domain.Ginseng.GinsengDiseases</c>.</summary>
    public string DiseaseCode { get; set; } = string.Empty;
    public DateTime DetectedOn { get; set; }
    public int? AffectedPlants { get; set; }
    public string Severity { get; set; } = "Medium";
    public string? Measures { get; set; }
    /// <summary>Treating hoặc Resolved.</summary>
    public string Status { get; set; } = "Treating";
    public string RecordedByUserId { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAt { get; set; }
    public string? ResolvedByUserId { get; set; }
    public string? ResolutionNote { get; set; }
    public bool IsDeleted { get; set; }
}
