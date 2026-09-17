using System.Text.Json.Serialization;

namespace IGMS.Application.DTOs;

/// <summary>
/// DTO for command execution acknowledgment from ESP32.
/// Topic: igms/actuator/{garden_id}/{device_id}/ack
/// </summary>
public class CommandAckDto
{
    [JsonPropertyName("command_id")]
    public string CommandId { get; set; } = string.Empty;

    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty; // SUCCESS, FAILED

    [JsonPropertyName("relay_id")]
    public int RelayId { get; set; }

    [JsonPropertyName("executed_at")]
    public DateTime ExecutedAt { get; set; }
}
