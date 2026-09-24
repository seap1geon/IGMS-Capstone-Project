using Microsoft.AspNetCore.Mvc;

namespace IGMS.WebAdmin.Controllers;

[Route("Farmer/[action]")]
public class FarmerController : Controller
{
    [HttpGet]
    [Route("~/Farmer")]
    [Route("~/Farmer/Index")]
    public IActionResult Index()
    {
        return View();
    }

    [HttpGet]
    public IActionResult Devices()
    {
        return View();
    }

    [HttpGet]
    public IActionResult Alerts()
    {
        return View();
    }

    [HttpGet]
    public IActionResult Reports()
    {
        return View();
    }
}
