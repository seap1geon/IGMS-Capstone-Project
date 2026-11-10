using System.ComponentModel.DataAnnotations;

namespace IGMS.WebApi.Models;

public sealed class DeviceMutationRequest
{
    [Required, StringLength(100), RegularExpression(@"^[A-Za-z0-9_-]+$")]
    public string DeviceCode { get; set; } = "";
    [Required, StringLength(100)] public string DeviceType { get; set; } = "SensorNode";
    [Range(1, int.MaxValue)] public int GardenId { get; set; }
    [StringLength(1000)] public string? Description { get; set; }
    [StringLength(50)] public string? FirmwareVersion { get; set; }
    [Required, RegularExpression("^(Pending|Active|Disabled)$")]
    public string Status { get; set; } = "Pending";
}
