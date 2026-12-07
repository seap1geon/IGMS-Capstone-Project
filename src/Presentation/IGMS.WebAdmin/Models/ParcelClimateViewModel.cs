using IGMS.Application.DTOs;
using IGMS.Domain.Entities;

namespace IGMS.WebAdmin.Models;

public sealed record ParcelClimateViewModel(int ParcelId, DateOnly Date,
    IReadOnlyList<ParcelClimateProfile> Profiles, ParcelClimateDaily? Daily,
    ParcelClimateHeader? Header = null, string ActiveTab = "analytics", string? ProfileError = null,
    IReadOnlyList<ParcelDiseaseRecord>? Diseases = null, string IrrigationMode = "Manual",
    bool HasActiveAutoIrrigation = false, bool HasDiseaseLock = false);

/// <summary>Parcel identity shown on top of the climate page.</summary>
public sealed record ParcelClimateHeader(int ParcelId, string ParcelName, int GardenId, string GardenName,
    double? AreaSquareMeters, int? PlantCount, double IrrigationThreshold, string CultivationStatus,
    IReadOnlyList<ParcelClimateDevice> Devices);

public sealed record ParcelClimateDevice(int Id, string DeviceCode, string? DeviceType);

/// <summary>Settings of the shared analytics block (Views/FarmManager/_AnalyticsPanel.cshtml).</summary>
public sealed class ManagerAnalyticsPanelModel
{
    /// <summary>Lock the report to one parcel (parcel climate page). Null shows the garden/parcel filters (overview).</summary>
    public int? ParcelId { get; init; }
    public string Title { get; init; } = "Báo cáo phân tích vi khí hậu";
    public string Subtitle { get; init; } = "";
    /// <summary>Default scope name for the printout and CSV file.</summary>
    public string ScopeName { get; init; } = "Tất cả vườn quản lý";
    public string DefaultRange { get; init; } = "7d";
}
