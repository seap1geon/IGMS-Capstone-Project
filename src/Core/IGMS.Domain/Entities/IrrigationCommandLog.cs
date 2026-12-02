using IGMS.Domain.Common;

namespace IGMS.Domain.Entities;

/// <summary>
/// Logs an irrigation command sent to an ESP32 actuator and its execution result.
/// Maps to MQTT command and ACK JSON contracts.
/// </summary>
public class IrrigationCommandLog : BaseEntity
{
    public long Id { get; set; }
    public string CommandId { get; set; } = string.Empty;
    public string DeviceId { get; set; } = string.Empty;
    public int GardenId { get; set; }
    public int? ParcelId { get; set; }
    public int RelayId { get; set; }
    public string Action { get; set; } = string.Empty; // ON, OFF
    public int DurationSec { get; set; }
    public string Status { get; set; } = "Pending"; // Pending, SUCCESS, FAILED, TIMEOUT
    public string CommandSource { get; set; } = "Manual"; // Manual, Automatic
    public string? RequestedByUserId { get; set; }
    public string? FailureReason { get; set; }
    public DateTime? ExecutedAt { get; set; }
    public DateTime CommandSentAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    public Garden Garden { get; set; } = null!;
}
