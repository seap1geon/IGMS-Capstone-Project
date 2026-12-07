using IGMS.Domain.Entities;

namespace IGMS.Application.Interfaces;

/// <summary>
/// Repository interface for telemetry data persistence and querying.
/// </summary>
public interface ITelemetryRepository
{
    Task AddAsync(TelemetryLog telemetryLog, CancellationToken cancellationToken = default);
    Task<IEnumerable<TelemetryLog>> GetByGardenIdAsync(int gardenId, DateTime? from, DateTime? to, CancellationToken cancellationToken = default);
    Task<IEnumerable<TelemetryLog>> GetByDeviceIdAsync(string deviceId, DateTime? from, DateTime? to, CancellationToken cancellationToken = default, int? take = null);
    Task<TelemetryLog?> GetLatestByDeviceIdAsync(string deviceId, CancellationToken cancellationToken = default);
}
