using System.ComponentModel.DataAnnotations;

namespace IGMS.Application.DTOs;

public sealed class ParcelClimateProfileRequest
{
    [Required, StringLength(120)]
    public string GrowthStage { get; set; } = string.Empty;

    [Required, StringLength(1000)]
    public string SourceUrl { get; set; } = string.Empty;

    public bool Approved { get; set; }
    [Range(-40, 80)] public double HighTemperatureC { get; set; }
    [Range(-40, 80)] public double CriticalTemperatureC { get; set; }
    [Range(0, 100)] public double LowHumidityRh { get; set; }
    [Range(0, 100)] public double CriticalHumidityRh { get; set; }
    [Range(1, 120)] public int SustainMinutes { get; set; }
    [Range(1, 120)] public int RecoveryMinutes { get; set; }
    [Range(5, 120)] public int MaxSampleGapSeconds { get; set; }
}


public sealed record ClimateMetricSummary(int ValidSamples, float? Min, float? Max, double? Average,
    double CoveredMinutes, double BreachMinutes);

public sealed record ClimateHourlyPoint(int Hour, double? Temperature, double? Humidity);

public sealed record ClimateDailySeries(string DeviceId, int ProfileId, int Samples,
    ClimateMetricSummary Temperature, ClimateMetricSummary Humidity, IReadOnlyList<ClimateHourlyPoint> Hourly);

public sealed record ParcelClimateDaily(DateOnly Date, int UtcOffsetHours, IReadOnlyList<ClimateDailySeries> Series);
