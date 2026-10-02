using IGMS.Persistence;
using IGMS.WebAdmin.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IGMS.WebAdmin.Controllers;

public class DashboardController : Controller
{
    private readonly IGMSDbContext _context;

    public DashboardController(IGMSDbContext context)
    {
        _context = context;
    }

    public async Task<IActionResult> Index()
    {
        if (User.IsInRole("SystemAdmin"))
        {
            var model = new DashboardViewModel
            {
                TotalUsers = await _context.Users.CountAsync(),
                TotalGardens = await _context.Gardens.CountAsync(),
                TotalDevices = await _context.Devices.CountAsync(),
                OnlineDevices = await _context.Devices.CountAsync(d => d.Status == "Online" || d.Status == "Active")
            };
            return View("SystemAdminDashboard", model);
        }
        
        return View();
    }

    [HttpGet]
    public async Task<IActionResult> CheckMqttStatus()
    {
        // Simple TCP Ping to MQTT Broker
        var host = "127.0.0.1";
        var port = 1883;
        var timeoutMs = 2000;
        var stopwatch = new System.Diagnostics.Stopwatch();

        try
        {
            stopwatch.Start();
            using var client = new System.Net.Sockets.TcpClient();
            using var cts = new CancellationTokenSource(timeoutMs);
            await client.ConnectAsync(host, port, cts.Token);
            stopwatch.Stop();

            return Json(new { status = "Online", latency = stopwatch.ElapsedMilliseconds });
        }
        catch (Exception)
        {
            return Json(new { status = "Offline", latency = 0 });
        }
    }
}
