using IGMS.Domain.Common;

namespace IGMS.Domain.Entities;

/// <summary>
/// Represents an IoT device (ESP32 sensor node) deployed in a garden.
/// </summary>
public class Device : BaseEntity
{
    public int Id { get; set; }
    public int GardenId { get; set; }
    public int? ParcelId { get; set; }
    public int? IrrigationRuleId { get; set; }
    public string DeviceCode { get; set; } = string.Empty;
    public string? DeviceType { get; set; }
    public string Status { get; set; } = "Pending";
    public DateTime? InstallDate { get; set; }
    public string? FirmwareVersion { get; set; }
    public string? Description { get; set; }
    public string? HardwareSwitchMode { get; set; }
    public string? HardwareLightStatus { get; set; }
    public string? HardwarePumpStatus { get; set; }
    public DateTime? HardwareStateUpdatedAt { get; set; }
    public double LightThresholdLow { get; set; } = 200.0;
    public double LightThresholdHigh { get; set; } = 500.0;
    public bool IsAutoLightEnabled { get; set; } = true;

    // Navigation properties
    public Garden Garden { get; set; } = null!;
    public Parcel? Parcel { get; set; }
    public IrrigationRule? IrrigationRule { get; set; }
}
