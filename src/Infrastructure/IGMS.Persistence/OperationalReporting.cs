using IGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace IGMS.Persistence;

public static class OperationalReporting
{
    public static IQueryable<IrrigationCommandLog> ConfirmedStarts(this IQueryable<IrrigationCommandLog> commands) =>
        commands.Where(c => c.Action == "ON" && (c.Status == "SUCCESS" || c.Status == "Acknowledged" || c.Status == "COMPLETED"));

    // Historical readings must use their recorded profile revision, not today's thresholds.
    public static async Task<double?> ClimateComplianceAsync(this IGMSDbContext db,
        IQueryable<TelemetryLog> telemetry, CancellationToken ct)
    {
        var eligible = from t in telemetry
                       join p in db.ParcelClimateProfiles.AsNoTracking() on t.ClimateProfileId equals (int?)p.Id
                       where t.ParcelId == p.ParcelId && p.EffectiveAt <= t.Timestamp && t.DataSource == "Device"
                           && t.AirTemperatureMeasured && t.AirHumidityMeasured
                           && t.AirTemp >= -40 && t.AirTemp <= 85
                           && t.AirHumidity >= 0 && t.AirHumidity <= 100
                       select new { t.AirTemp, t.AirHumidity, p.HighTemperatureC, p.LowHumidityRh };
        var count = await eligible.CountAsync(ct);
        if (count == 0) return null;
        var compliant = await eligible.CountAsync(t => t.AirTemp <= t.HighTemperatureC && t.AirHumidity >= t.LowHumidityRh, ct);
        return Math.Round(compliant * 100.0 / count, 1);
    }

    public static string PumpStatus(IrrigationCommandLog? command, DateTime now)
    {
        if (command is null) return "UNKNOWN";
        if (command.Status == "Pending") return "PENDING";
        if (command.Status == "COMPLETED") return "OFF";
        if (command.Status is not ("SUCCESS" or "Acknowledged")) return "UNKNOWN";
        if (command.Action == "OFF") return "OFF";
        if (command.Action == "ON" && command.DurationSec > 0 &&
            (command.ExecutedAt ?? command.CommandSentAt).AddSeconds(command.DurationSec) > now)
            return "ON";
        return "UNKNOWN";
    }
}
