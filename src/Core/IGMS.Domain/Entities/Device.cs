using IGMS.Domain.Common;

namespace IGMS.Domain.Entities;

/// <summary>
/// Represents an IoT device (ESP32 sensor node) deployed in a garden.
/// </summary>
public class Device : BaseEntity
{
    public int Id { get; set; }
    public int GardenId { get; set; }
    public string DeviceCode { get; set; } = string.Empty;
    public string? DeviceType { get; set; }
    public string Status { get; set; } = "Active";
    public DateTime? InstallDate { get; set; }
    public string? FirmwareVersion { get; set; }
    public string? Description { get; set; }

    // Navigation properties
    public Garden Garden { get; set; } = null!;
    public ICollection<TelemetryLog> TelemetryLogs { get; set; } = new List<TelemetryLog>();
    public ICollection<AlertLog> AlertLogs { get; set; } = new List<AlertLog>();
    public ICollection<IrrigationCommandLog> IrrigationCommandLogs { get; set; } = new List<IrrigationCommandLog>();
}
