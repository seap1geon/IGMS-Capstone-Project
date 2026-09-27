using IGMS.WebAdmin.Models;
using Microsoft.AspNetCore.Mvc;

namespace IGMS.WebAdmin.Controllers;

public class DashboardController : Controller
{
    public IActionResult Index()
    {
        if (User.IsInRole("SystemAdmin"))
        {
            var model = new DashboardViewModel
            {
                TotalUsers = 5,
                TotalGardens = 2,
                TotalDevices = 3,
                OnlineDevices = 2
            };
            return View("SystemAdminDashboard", model);
        }
        
        return View();
    }
}
