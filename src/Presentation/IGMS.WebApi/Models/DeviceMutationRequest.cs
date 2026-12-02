using System.ComponentModel.DataAnnotations;

namespace IGMS.WebApi.Models;

public sealed class DeviceMutationRequest
{
    [StringLength(100), RegularExpression(@"^[A-Za-z0-9_-]+$")]
    public string? DeviceCode { get; set; }
    [StringLength(100)] public string? DeviceType { get; set; }
    [Range(0, int.MaxValue)] public int GardenId { get; set; }
    public int? ParcelId { get; set; }
    public DateTime? InstallDate { get; set; }
    [StringLength(1000)] public string? Description { get; set; }
    [StringLength(50)] public string? FirmwareVersion { get; set; }
    [RegularExpression("^(Pending|Active|Disabled|Inactive|Maintenance)$")]
    public string? Status { get; set; }
}
