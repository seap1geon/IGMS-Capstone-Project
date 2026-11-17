namespace IGMS.Domain.Entities;

/// <summary>An immutable revision of the climate rules for a parcel of Ngọc Linh ginseng.</summary>
public sealed class ParcelClimateProfile
{
    public int Id { get; set; }
    public int ParcelId { get; set; }
    public Parcel Parcel { get; set; } = null!;
    public string GrowthStage { get; set; } = string.Empty;
    public string SourceUrl { get; set; } = string.Empty;
    public string RecordedByUserId { get; set; } = string.Empty;
    public bool Approved { get; set; }
    public DateTime EffectiveAt { get; set; }
    public double HighTemperatureC { get; set; }
    public double CriticalTemperatureC { get; set; }
    public double LowHumidityRh { get; set; }
    public double CriticalHumidityRh { get; set; }
    public int SustainMinutes { get; set; }
    public int RecoveryMinutes { get; set; }
    public int MaxSampleGapSeconds { get; set; }
}
