namespace IGMS.MobileApp.Models;

/// <summary>
/// Telemetry timestamps are stored as UTC in SQL datetime2 columns. When the API
/// serializes those values without an offset, System.Text.Json reads them as
/// DateTimeKind.Unspecified; treat those values as UTC rather than device-local time.
/// </summary>
public static class TelemetryTimestamp
{
    public static DateTime AsUtc(DateTime timestamp) => timestamp.Kind switch
    {
        DateTimeKind.Utc => timestamp,
        DateTimeKind.Local => timestamp.ToUniversalTime(),
        _ => DateTime.SpecifyKind(timestamp, DateTimeKind.Utc)
    };
}
