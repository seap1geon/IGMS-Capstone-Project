using Microsoft.AspNetCore.Mvc;

namespace IGMS.WebAdmin.Controllers;

public class ParcelController : Controller
{
    public IActionResult Index()
    {
        return View();
    }
}
