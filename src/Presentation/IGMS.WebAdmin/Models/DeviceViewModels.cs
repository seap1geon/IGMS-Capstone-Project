using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IGMS.WebAdmin.Models;

public class DeviceListViewModel
{
    public string Id { get; set; } = string.Empty;
    public string MacAddress { get; set; } = string.Empty;
    public string DeviceType { get; set; } = string.Empty; // e.g. "SensorNode", "ActuatorNode"
    public string Status { get; set; } = string.Empty; // "Online", "Offline"
    public string? AssignedGardenName { get; set; }
}

public class DeviceCreateViewModel
{
    [Required(ErrorMessage = "MAC Address là bắt buộc.")]
    [RegularExpression(@"^([0-9A-Fa-f]{2}[:-]){5}([0-9A-Fa-f]{2})$", ErrorMessage = "MAC Address không hợp lệ (VD: 00:1B:44:11:3A:B7).")]
    public string MacAddress { get; set; } = string.Empty;

    [Required(ErrorMessage = "Loại thiết bị là bắt buộc.")]
    public string DeviceType { get; set; } = string.Empty;

    public int? AssignedGardenId { get; set; }

    public List<SelectListItem> DeviceTypes { get; set; } = new List<SelectListItem>
    {
        new SelectListItem { Value = "SensorNode", Text = "Sensor Node (Cảm biến)" },
        new SelectListItem { Value = "ActuatorNode", Text = "Actuator Node (Điều khiển)" },
        new SelectListItem { Value = "Gateway", Text = "Gateway (Bộ định tuyến)" }
    };

    public List<SelectListItem> Gardens { get; set; } = new List<SelectListItem>();
}
