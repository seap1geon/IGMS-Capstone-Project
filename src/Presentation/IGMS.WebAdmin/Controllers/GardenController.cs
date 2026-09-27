using IGMS.WebAdmin.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IGMS.WebAdmin.Controllers;

[Authorize(Roles = "SystemAdmin")]
public class GardenController : Controller
{
    // Mock Data
    private static List<GardenListViewModel> _gardens = new List<GardenListViewModel>
    {
        new GardenListViewModel { Id = 1, Name = "Vườn Sâm Đỉnh Ngọc Linh A", Location = "Quảng Nam", AreaSquareMeters = 5000, ParcelsCount = 3, ManagerName = "Nguyen Van A" },
        new GardenListViewModel { Id = 2, Name = "Vườn Sâm Kon Tum B", Location = "Kon Tum", AreaSquareMeters = 3000, ParcelsCount = 2, ManagerName = "Le Thi B" }
    };

    private static List<SelectListItem> _mockManagers = new List<SelectListItem>
    {
        new SelectListItem { Value = "manager1_id", Text = "Nguyen Van A (manager_a@igms.vn)" },
        new SelectListItem { Value = "manager2_id", Text = "Le Thi B (manager_b@igms.vn)" }
    };

    public IActionResult Index()
    {
        return View(_gardens);
    }

    public IActionResult Create()
    {
        var model = new GardenCreateViewModel
        {
            AvailableManagers = _mockManagers
        };
        return View(model);
    }

    [HttpPost]
    public IActionResult Create(GardenCreateViewModel model)
    {
        if (ModelState.IsValid)
        {
            var newId = _gardens.Any() ? _gardens.Max(g => g.Id) + 1 : 1;
            var manager = _mockManagers.FirstOrDefault(m => m.Value == model.ManagerId);
            _gardens.Add(new GardenListViewModel
            {
                Id = newId,
                Name = model.Name,
                Location = model.Location,
                AreaSquareMeters = model.AreaSquareMeters,
                ParcelsCount = 0,
                ManagerName = manager?.Text?.Split(" (")[0]
            });
            AuditLogsController.AddLog("CREATE", User.Identity?.Name ?? "admin@igms.vn", $"Tạo mới vùng trồng: {model.Name}", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");
            TempData["SuccessMessage"] = "Thêm vùng trồng mới thành công.";
            return RedirectToAction(nameof(Index));
        }
        
        model.AvailableManagers = _mockManagers;
        return View(model);
    }

    public IActionResult Edit(int id)
    {
        var garden = _gardens.FirstOrDefault(g => g.Id == id);
        if (garden == null) return NotFound();

        var model = new GardenEditViewModel
        {
            Id = garden.Id,
            Name = garden.Name,
            Location = garden.Location,
            AreaSquareMeters = garden.AreaSquareMeters,
            ManagerId = _mockManagers.FirstOrDefault(m => m.Text.StartsWith(garden.ManagerName ?? ""))?.Value ?? "",
            AvailableManagers = _mockManagers
        };
        return View(model);
    }

    [HttpPost]
    public IActionResult Edit(GardenEditViewModel model)
    {
        if (ModelState.IsValid)
        {
            var garden = _gardens.FirstOrDefault(g => g.Id == model.Id);
            if (garden != null)
            {
                garden.Name = model.Name;
                garden.Location = model.Location;
                garden.AreaSquareMeters = model.AreaSquareMeters;
                var manager = _mockManagers.FirstOrDefault(m => m.Value == model.ManagerId);
                garden.ManagerName = manager?.Text?.Split(" (")[0];
                
                AuditLogsController.AddLog("UPDATE", User.Identity?.Name ?? "admin@igms.vn", $"Cập nhật vùng trồng: {model.Name}", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");
                TempData["SuccessMessage"] = "Cập nhật thông tin vùng trồng thành công.";
            }
            return RedirectToAction(nameof(Index));
        }
        
        model.AvailableManagers = _mockManagers;
        return View(model);
    }
}
