using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace IGMS.Persistence.Repositories;

/// <summary>
/// EF Core implementation of the telemetry repository.
/// </summary>
public class TelemetryRepository : ITelemetryRepository
{
    private readonly IGMSDbContext _context;

    public TelemetryRepository(IGMSDbContext context)
    {
        _context = context;
    }

    public async Task AddAsync(TelemetryLog telemetryLog, CancellationToken cancellationToken = default)
    {
        await _context.TelemetryLogs.AddAsync(telemetryLog, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<IEnumerable<TelemetryLog>> GetByGardenIdAsync(int gardenId, DateTime? from, DateTime? to, CancellationToken cancellationToken = default)
    {
        var query = _context.TelemetryLogs
            .Where(t => t.GardenId == gardenId);

        if (from.HasValue)
            query = query.Where(t => t.Timestamp >= from.Value);

        if (to.HasValue)
            query = query.Where(t => t.Timestamp <= to.Value);

        return await query
            .OrderByDescending(t => t.Timestamp)
            .ToListAsync(cancellationToken);
    }

    public async Task<IEnumerable<TelemetryLog>> GetByDeviceIdAsync(string deviceId, DateTime? from, DateTime? to, CancellationToken cancellationToken = default, int? take = null)
    {
        var query = _context.TelemetryLogs
            .Where(t => t.DeviceId == deviceId);

        if (from.HasValue)
            query = query.Where(t => t.Timestamp >= from.Value);

        if (to.HasValue)
            query = query.Where(t => t.Timestamp <= to.Value);

        IQueryable<TelemetryLog> ordered = query.OrderByDescending(t => t.Timestamp);
        if (take is > 0)
            ordered = ordered.Take(take.Value);

        return await ordered.ToListAsync(cancellationToken);
    }

    public async Task<TelemetryLog?> GetLatestByDeviceIdAsync(string deviceId, CancellationToken cancellationToken = default)
    {
        return await _context.TelemetryLogs
            .Where(t => t.DeviceId == deviceId)
            .OrderByDescending(t => t.Timestamp)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
