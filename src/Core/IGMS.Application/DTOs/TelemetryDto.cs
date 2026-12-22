using System.Text.Json.Serialization;

namespace IGMS.Application.DTOs;

/// <summary>
/// DTO matching the MQTT telemetry JSON contract from ESP32 devices.
/// Topic: igms/telemetry/{garden_id}/{device_id}
/// </summary>
public class TelemetryDto
{
    public int? ParcelId { get; set; }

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

    [JsonPropertyName("data_source")]
    public string DataSource { get; set; } = "Device";

    [JsonPropertyName("air_temp_measured")]
    public bool AirTemperatureMeasured { get; set; }

    [JsonPropertyName("air_humidity_measured")]
    public bool AirHumidityMeasured { get; set; }

    [JsonIgnore]
    public int? ClimateProfileId { get; set; }

    [JsonPropertyName("pump_status")]
    public string? PumpStatus { get; set; }

    [JsonPropertyName("duration_sec")]
    public int? DurationSec { get; set; }

    [JsonPropertyName("light_status")]
    public string? LightStatus { get; set; }

    [JsonPropertyName("switch_mode")]
    public string? SwitchMode { get; set; }
}
