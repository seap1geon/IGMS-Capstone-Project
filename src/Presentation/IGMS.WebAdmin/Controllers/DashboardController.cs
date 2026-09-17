using Microsoft.AspNetCore.Mvc;

namespace IGMS.WebAdmin.Controllers;

public class DashboardController : Controller
{
    public IActionResult Index()
    {
        return View();
    }
}
