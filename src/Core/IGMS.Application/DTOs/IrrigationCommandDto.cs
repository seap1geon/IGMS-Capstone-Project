using System.Text.Json.Serialization;

namespace IGMS.Application.DTOs;

/// <summary>
/// DTO for irrigation actuator commands sent to ESP32 devices.
/// Topic: igms/actuator/{garden_id}/{device_id}/command
/// </summary>
public class IrrigationCommandDto
{
    [JsonPropertyName("command_id")]
    public string CommandId { get; set; } = string.Empty;

    [JsonPropertyName("relay_id")]
    public int RelayId { get; set; }

    [JsonPropertyName("action")]
    public string Action { get; set; } = string.Empty; // ON, OFF

    [JsonPropertyName("duration_sec")]
    public int DurationSec { get; set; }
}
