using System.Text.Json.Serialization;

namespace IGMS.MobileApp.Models;

public sealed class TelemetryReading
{
    [JsonPropertyName("device_id")]
    public string DeviceId { get; set; } = string.Empty;

    [JsonPropertyName("garden_id")]
    public int GardenId { get; set; }

    [JsonPropertyName("timestamp")]
    public DateTime Timestamp { get; set; }

    [JsonPropertyName("soil_moisture")]
    public double SoilMoisture { get; set; }

    [JsonPropertyName("air_temp")]
    public double AirTemp { get; set; }

    [JsonPropertyName("air_humidity")]
    public double AirHumidity { get; set; }

    [JsonPropertyName("light_lux")]
    public double LightLux { get; set; }

    [JsonPropertyName("battery_pct")]
    public int BatteryPct { get; set; }

    [JsonPropertyName("rssi_dbm")]
    public int RssiDbm { get; set; }

    [JsonPropertyName("switch_mode")]
    public string? SwitchMode { get; set; }

    [JsonPropertyName("pump_status")]
    public string? PumpStatus { get; set; }

    [JsonPropertyName("light_status")]
    public string? LightStatus { get; set; }
}
