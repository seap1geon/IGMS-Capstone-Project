using IGMS.WebAdmin.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IGMS.WebAdmin.Controllers;

[Authorize(Roles = "SystemAdmin")]
public class DeviceController : Controller
{
    // Mock Data
    private static List<DeviceListViewModel> _devices = new List<DeviceListViewModel>
    {
        new DeviceListViewModel { Id = "DEV-001", MacAddress = "00:1B:44:11:3A:B7", DeviceType = "SensorNode", Status = "Online", AssignedGardenName = "Vườn Sâm Đỉnh Ngọc Linh A" },
        new DeviceListViewModel { Id = "DEV-002", MacAddress = "00:1B:44:11:3A:B8", DeviceType = "ActuatorNode", Status = "Offline", AssignedGardenName = "Vườn Sâm Đỉnh Ngọc Linh A" },
        new DeviceListViewModel { Id = "DEV-003", MacAddress = "00:1B:44:11:3A:C1", DeviceType = "Gateway", Status = "Online", AssignedGardenName = null }
    };

    private static List<SelectListItem> _mockGardens = new List<SelectListItem>
    {
        new SelectListItem { Value = "1", Text = "Vườn Sâm Đỉnh Ngọc Linh A" },
        new SelectListItem { Value = "2", Text = "Vườn Sâm Kon Tum B" }
    };

    public IActionResult Index()
    {
        return View(_devices);
    }

    public IActionResult Create()
    {
        var model = new DeviceCreateViewModel
        {
            Gardens = _mockGardens
        };
        return View(model);
    }

    [HttpPost]
    public IActionResult Create(DeviceCreateViewModel model)
    {
        if (ModelState.IsValid)
        {
            var gardenName = _mockGardens.FirstOrDefault(g => g.Value == model.AssignedGardenId?.ToString())?.Text;
            _devices.Add(new DeviceListViewModel
            {
                Id = "DEV-" + new Random().Next(100, 999),
                MacAddress = model.MacAddress,
                DeviceType = model.DeviceType,
                Status = "Offline", // Default status
                AssignedGardenName = gardenName
            });
            AuditLogsController.AddLog("CREATE", User.Identity?.Name ?? "admin@igms.vn", $"Đăng ký thiết bị mới: {model.MacAddress}", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");
            TempData["SuccessMessage"] = "Thêm thiết bị mới thành công.";
            return RedirectToAction(nameof(Index));
        }

        model.Gardens = _mockGardens;
        return View(model);
    }
}
