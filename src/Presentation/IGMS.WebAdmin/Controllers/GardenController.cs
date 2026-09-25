using Microsoft.AspNetCore.Mvc;

namespace IGMS.WebAdmin.Controllers;

public class GardenController : Controller
{
    public IActionResult Index()
    {
        return View();
    }
}
