using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IGMS.WebAdmin.Controllers;

[Authorize(Roles = "SystemAdmin,FarmManager,Farmer")]
public class TelemetryController : Controller
{
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Token()
    {
        var token = User.FindFirst("access_token")?.Value;
        return string.IsNullOrWhiteSpace(token) ? Unauthorized() : Ok(new { accessToken = token });
    }
}
