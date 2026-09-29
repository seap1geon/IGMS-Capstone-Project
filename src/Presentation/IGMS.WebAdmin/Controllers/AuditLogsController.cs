using IGMS.WebAdmin.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IGMS.WebAdmin.Controllers;

[Authorize(Roles = "SystemAdmin")]
public class AuditLogsController : Controller
{
    // Global static list to act as Mock DB for the session
    private static List<AuditLogViewModel> _mockLogs = new List<AuditLogViewModel>
    {
        new AuditLogViewModel { Timestamp = DateTime.Now.AddMinutes(-5), Action = "CREATE", Actor = "admin@igms.vn", Description = "Đã thêm thiết bị mới DEV-003 vào hệ thống", IpAddress = "192.168.1.45" },
        new AuditLogViewModel { Timestamp = DateTime.Now.AddMinutes(-120), Action = "UPDATE", Actor = "admin@igms.vn", Description = "Cập nhật quyền truy cập cho user: farmmanager1", IpAddress = "192.168.1.45" },
        new AuditLogViewModel { Timestamp = DateTime.Now.AddDays(-1), Action = "DELETE", Actor = "admin@igms.vn", Description = "Xóa thiết bị lỗi DEV-999 khỏi cơ sở dữ liệu", IpAddress = "14.248.90.11" },
        new AuditLogViewModel { Timestamp = DateTime.Now.AddDays(-2), Action = "WARN", Actor = "SYSTEM", Description = "Đăng nhập sai mật khẩu 5 lần từ địa chỉ IP lạ", IpAddress = "113.190.22.5" }
    };

    public IActionResult Index()
    {
        var logs = _mockLogs.OrderByDescending(l => l.Timestamp).ToList();
        return View(logs);
    }

    // Helper method to add logs from other controllers
    public static void AddLog(string action, string actor, string description, string ipAddress = "127.0.0.1")
    {
        _mockLogs.Add(new AuditLogViewModel
        {
            Timestamp = DateTime.Now,
            Action = action,
            Actor = actor,
            Description = description,
            IpAddress = ipAddress
        });
    }
}
