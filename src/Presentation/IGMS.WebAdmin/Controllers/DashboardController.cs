using IGMS.Persistence;
using IGMS.WebAdmin.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace IGMS.WebAdmin.Controllers;
public class DashboardController(IGMSDbContext db, AdminDeviceService devices, IConfiguration config) : Controller
{
    private async Task<DashboardViewModel> Summary()
    {
        var list = await devices.ListAsync();
        return new DashboardViewModel { TotalUsers = await db.Users.CountAsync(), ActiveUsers = await db.Users.CountAsync(u => u.IsActive),
            TotalGardens = await db.Gardens.CountAsync(g => !g.IsDeleted), TotalDevices = list.Count,
            OnlineDevices = list.Count(d => d.Status == "Online"), PendingDevices = list.Count(d => d.Status == "Pending"),
            OfflineDevices = list.Count(d => d.Status == "Offline"), DisabledDevices = list.Count(d => d.Status == "Disabled"),
            AttentionDevices = list.Where(d => d.Status == "Offline").OrderBy(d => d.LastReceivedAt).ToList() };
    }
    public async Task<IActionResult> Index() => User.IsInRole("SystemAdmin") ? View("SystemAdminDashboard", await Summary()) : View();
    [Authorize(Roles = "SystemAdmin")]
    public async Task<IActionResult> Report()
    {
        var s = await Summary();
        return File(AdminSpreadsheet.Create(new[] { new[] { "Chỉ số", "Giá trị" }, new[] { "Thời điểm (UTC+7)", DateTime.UtcNow.AddHours(7).ToString("yyyy-MM-dd HH:mm:ss") }, new[] { "Người dùng", s.TotalUsers.ToString() }, new[] { "Tài khoản hoạt động", s.ActiveUsers.ToString() }, new[] { "Vườn", s.TotalGardens.ToString() }, new[] { "Thiết bị", s.TotalDevices.ToString() }, new[] { "Đang kết nối", s.OnlineDevices.ToString() }, new[] { "Chờ kết nối", s.PendingDevices.ToString() }, new[] { "Mất kết nối", s.OfflineDevices.ToString() }, new[] { "Ngừng sử dụng", s.DisabledDevices.ToString() } }), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "IGMS-TongQuan.xlsx");
    }
    [HttpGet]
    public async Task<IActionResult> CheckMqttStatus()
    {
        var host = config["Mqtt:Host"] ?? "localhost";
        var port = config.GetValue<int?>("Mqtt:Port") ?? 1883;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            using var client = new System.Net.Sockets.TcpClient();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(HttpContext.RequestAborted);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            await client.ConnectAsync(host, port, timeout.Token);
            return Json(new { status = "Online", latency = watch.ElapsedMilliseconds, host, port });
        }
        catch (Exception ex) when (ex is System.Net.Sockets.SocketException or OperationCanceledException or ArgumentException)
        { return Json(new { status = "Offline", latency = (long?)null, host, port }); }
    }
    [Authorize(Roles = "SystemAdmin")]
    public async Task<IActionResult> Notifications() => Json(new { offline = (await devices.ListAsync()).Count(d => d.Status == "Offline") });
}
