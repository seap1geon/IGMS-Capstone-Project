using IGMS.Domain.Common;

namespace IGMS.Domain.Entities;

/// <summary>
/// Stores a single telemetry reading from an ESP32 sensor node.
/// Maps directly to the MQTT telemetry JSON contract.
/// </summary>
public class TelemetryLog : BaseEntity
{
    public long Id { get; set; }
    public string DeviceId { get; set; } = string.Empty;
    public int GardenId { get; set; }
    public DateTime Timestamp { get; set; }
    public double SoilMoisture { get; set; }
    public double AirTemp { get; set; }
    public double AirHumidity { get; set; }
    public double LightLux { get; set; }
    public int BatteryPct { get; set; }
    public int RssiDbm { get; set; }
    public string DataSource { get; set; } = "Unknown";

    // Navigation properties
    public Garden Garden { get; set; } = null!;
}
