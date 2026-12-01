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

    public static (bool IsIrrigating, int RemainingSec, string PumpStatus) ResolvePumpState(
        bool isOnline,
        IrrigationCommandLog? latestRelay1Command,
        string? hardwarePumpStatus,
        DateTime? hardwareStateUpdatedAtUtc,
        DateTime nowUtc)
    {
        var cmdPumpStatus = PumpStatus(latestRelay1Command, nowUtc);
        var cmdIrrigating = false;
        var remainingSec = 0;

        if (latestRelay1Command is not null)
        {
            var sentAt = DateTime.SpecifyKind(latestRelay1Command.CommandSentAt, DateTimeKind.Utc);
            if (IGMS.Application.DTOs.MonitoringRules.IsIrrigating(latestRelay1Command.Action, latestRelay1Command.Status, sentAt, latestRelay1Command.DurationSec, nowUtc))
            {
                var hwStoppedAfterAck = isOnline
                    && string.Equals(IGMS.Application.DTOs.MonitoringRules.NormalizeRelayStatus(hardwarePumpStatus), "OFF", StringComparison.Ordinal)
                    && latestRelay1Command.Status is "Acknowledged" or "SUCCESS"
                    && hardwareStateUpdatedAtUtc.HasValue
                    && DateTime.SpecifyKind(hardwareStateUpdatedAtUtc.Value, DateTimeKind.Utc) > sentAt.AddSeconds(5);
                if (!hwStoppedAfterAck)
                {
                    cmdIrrigating = true;
                    remainingSec = IGMS.Application.DTOs.MonitoringRules.IrrigationRemainingSeconds(sentAt, latestRelay1Command.DurationSec, nowUtc);
                }
            }
        }

        var hwPumpOn = isOnline && string.Equals(IGMS.Application.DTOs.MonitoringRules.NormalizeRelayStatus(hardwarePumpStatus), "ON", StringComparison.Ordinal);
        if (hwPumpOn || (cmdIrrigating && cmdPumpStatus == "ON"))
            return (true, remainingSec, "ON");
        if (cmdIrrigating)
            return (true, remainingSec, cmdPumpStatus);
        if (isOnline && string.Equals(IGMS.Application.DTOs.MonitoringRules.NormalizeRelayStatus(hardwarePumpStatus), "OFF", StringComparison.Ordinal))
            return (false, 0, "OFF");
        return (false, 0, cmdPumpStatus);
    }
}
