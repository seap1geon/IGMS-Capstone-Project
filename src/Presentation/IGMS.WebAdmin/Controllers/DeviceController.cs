using Microsoft.AspNetCore.Mvc;

namespace IGMS.WebAdmin.Controllers;

public class DeviceController : Controller
{
    public IActionResult Index()
    {
        return View();
    }
}
