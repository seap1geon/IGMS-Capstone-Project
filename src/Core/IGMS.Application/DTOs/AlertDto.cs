using System.Text.Json.Serialization;

namespace IGMS.Application.DTOs;

/// <summary>
/// DTO for alert notifications triggered by threshold breaches.
/// </summary>
public class AlertDto
{
    [JsonPropertyName("device_id")]
    public string? DeviceId { get; set; }

    [JsonPropertyName("garden_id")]
    public int GardenId { get; set; }

    [JsonPropertyName("alert_type")]
    public string AlertType { get; set; } = string.Empty;

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;

    [JsonPropertyName("severity")]
    public string Severity { get; set; } = "Warning";

    [JsonPropertyName("triggered_at")]
    public DateTime TriggeredAt { get; set; }
}
