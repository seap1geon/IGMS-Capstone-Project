using IGMS.Application.DTOs;

namespace IGMS.Application.Interfaces;

/// <summary>
/// Service interface for alert evaluation, creation, and dispatching.
/// </summary>
public interface IAlertService
{
    Task EvaluateAndAlertAsync(TelemetryDto telemetry, CancellationToken cancellationToken = default);
    Task<IEnumerable<AlertDto>> GetActiveAlertsAsync(int gardenId, CancellationToken cancellationToken = default);
    Task AcknowledgeAlertAsync(long alertId, CancellationToken cancellationToken = default);
}
