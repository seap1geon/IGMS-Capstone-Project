using IGMS.Application.DTOs;

namespace IGMS.Application.Interfaces;

/// <summary>
/// Microclimate and irrigation analytics for FarmManagers (and SystemAdmins), shared by the WebAdmin portal and the WebApi (mobile).
/// Scope: every managed garden, one garden, or one parcel. Methods return null when the garden or parcel is outside the caller's scope.
/// </summary>
public interface IManagerReportService
{
    Task<ManagerReportScopeDto> GetScopeAsync(ManagerScopeActor actor, CancellationToken ct);

    Task<ManagerReportSummaryDto?> GetSummaryAsync(ManagerScopeActor actor, ManagerReportQuery query, CancellationToken ct);

    Task<ManagerReportSeriesDto?> GetSeriesAsync(ManagerScopeActor actor, ManagerReportQuery query, CancellationToken ct);

    /// <summary>Alerts raised for a parcel or by the devices installed on it.</summary>
    Task<ManagerAlertPageDto?> GetParcelAlertsAsync(ManagerScopeActor actor, int parcelId, bool? acknowledged, string? search,
        int page, int pageSize, CancellationToken ct);

    /// <summary>Marks a parcel alert as handled (or reopens it). Returns false when the alert is not part of the parcel.</summary>
    Task<bool> SetParcelAlertAcknowledgedAsync(ManagerScopeActor actor, int parcelId, long alertId, bool acknowledged, CancellationToken ct);
}
