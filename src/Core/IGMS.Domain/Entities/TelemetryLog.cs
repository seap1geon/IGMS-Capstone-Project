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
    public int? ClimateProfileId { get; set; }
    public bool AirTemperatureMeasured { get; set; }
    public bool AirHumidityMeasured { get; set; }
    public int GardenId { get; set; }
    public int? ParcelId { get; set; }
    public DateTime Timestamp { get; set; }
    // SQL Server columns are REAL (4-byte floating point), so these use float.
    public float SoilMoisture { get; set; }
    public float AirTemp { get; set; }
    public float AirHumidity { get; set; }
    public float LightLux { get; set; }
    public int BatteryPct { get; set; }
    public int RssiDbm { get; set; }
    public string DataSource { get; set; } = "Unknown";

    // Navigation properties
    public Garden Garden { get; set; } = null!;
}
