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
            var result = client.BeginConnect(host, port, null, null);
            var success = result.AsyncWaitHandle.WaitOne(TimeSpan.FromMilliseconds(timeoutMs));

            stopwatch.Stop();

            if (success)
            {
                client.EndConnect(result);
                return Json(new { status = "Online", latency = stopwatch.ElapsedMilliseconds });
            }
            else
            {
                return Json(new { status = "Offline", latency = 0 });
            }
        }
        catch (Exception)
        {
            return Json(new { status = "Offline", latency = 0 });
        }
    }
}
