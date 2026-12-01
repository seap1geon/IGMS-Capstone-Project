using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using IGMS.WebAdmin.Models;

namespace IGMS.WebAdmin.Controllers;

public class HomeController : Controller
{
    private readonly ILogger<HomeController> _logger;

    public HomeController(ILogger<HomeController> logger)
    {
        _logger = logger;
    }

    public IActionResult Index()
    {
        return View();
    }

    public IActionResult Privacy()
    {
        return View();
    }

    /// <summary>Lỗi chưa xử lý (500): hiện trang lỗi của IGMS thay cho trang mặc định.</summary>
    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        Response.StatusCode = StatusCodes.Status500InternalServerError;
        return View("Error", ErrorViewModel.For(500, Activity.Current?.Id ?? HttpContext.TraceIdentifier));
    }

    /// <summary>Trang cho các mã lỗi trả về không kèm nội dung (404, 400, 403...).</summary>
    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    [Route("Home/StatusCode/{code:int}")]
    public IActionResult StatusCodePage(int code)
    {
        var requestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
        var model = ErrorViewModel.For(code, requestId);
        Response.StatusCode = code is >= 400 and <= 599 ? code : StatusCodes.Status500InternalServerError;
        return View("Error", model);
    }
}
