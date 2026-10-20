using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
namespace IGMS.WebAdmin.Models;
public class DeviceListViewModel
{
    public int Id { get; set; }
    public string DeviceCode { get; set; } = "";
    public string DeviceType { get; set; } = "";
    public string Status { get; set; } = "Pending";
    public string AssignedGardenName { get; set; } = "";
    public int GardenId { get; set; }
    public DateTime? LastReceivedAt { get; set; }
    public DateTime? LastSimulatedAt { get; set; }
    public string? FirmwareVersion { get; set; }
    public string? Description { get; set; }
    public int? ParcelId { get; set; }
    public string StatusLabel => Status switch { "Online" => "Đang kết nối", "Offline" => "Mất kết nối", "Disabled" => "Ngừng sử dụng", _ => "Chờ kết nối" };
    public string StatusColor => Status switch { "Online" => "success", "Offline" => "danger", "Disabled" => "secondary", _ => "warning" };
}
public class DeviceCreateViewModel
{
    public int Id { get; set; }
    [Required, StringLength(100), RegularExpression(@"^[A-Za-z0-9_-]+$", ErrorMessage = "Chỉ dùng chữ không dấu, số, dấu gạch ngang hoặc gạch dưới.")]
    public string DeviceCode { get; set; } = "";
    [Required, StringLength(100)] public string DeviceType { get; set; } = "SensorNode";
    [Range(1, int.MaxValue, ErrorMessage = "Vui lòng chọn vườn.")] public int AssignedGardenId { get; set; }
    [StringLength(1000)] public string? Description { get; set; }
    public bool Disabled { get; set; }
    public List<SelectListItem> Gardens { get; set; } = new();
}
public class DevicePageViewModel
{
    public List<DeviceListViewModel> Devices { get; set; } = new();
    public string? Query { get; set; }
    public string? Status { get; set; }
}
