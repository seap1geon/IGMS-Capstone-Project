using IGMS.Domain.Entities;
using IGMS.Persistence;
using IGMS.WebAdmin.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace IGMS.WebAdmin.Controllers;
[Authorize(Roles = "SystemAdmin")]
public class AuditLogsController(IGMSDbContext db) : Controller
{
    private IQueryable<AdminAuditLog> Filter(string? q, string? actionFilter, DateTime? from, DateTime? to)
    {
        var logs = db.AdminAuditLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q)) logs = logs.Where(l => l.Actor.Contains(q) || l.Description.Contains(q));
        if (!string.IsNullOrWhiteSpace(actionFilter)) logs = logs.Where(l => l.Action == actionFilter);
        // Date inputs represent calendar dates in Vietnam / Bangkok (UTC+7).
        if (from.HasValue) { var start = DateTime.SpecifyKind(from.Value.Date.AddHours(-7), DateTimeKind.Utc); logs = logs.Where(l => l.Timestamp >= start); }
        if (to.HasValue) { var end = DateTime.SpecifyKind(to.Value.Date.AddDays(1).AddHours(-7), DateTimeKind.Utc); logs = logs.Where(l => l.Timestamp < end); }
        return logs;
    }
    public async Task<IActionResult> Index(string? q, string? actionFilter, DateTime? from, DateTime? to, int page = 1)
    {
        var logs = Filter(q, actionFilter, from, to); var total = await logs.CountAsync();
        var pages = Math.Max(1, (int)Math.Ceiling(total / 30d)); page = Math.Clamp(page, 1, pages);
        return View(new AdminAuditPage { Logs = await logs.OrderByDescending(l => l.Timestamp).ThenByDescending(l => l.Id).Skip((page-1)*30).Take(30).ToListAsync(), Query = q, ActionFilter = actionFilter, From = from, To = to, Page = page, TotalPages = pages, Total = total });
    }
    public async Task<IActionResult> Export(string? q, string? actionFilter, DateTime? from, DateTime? to)
    {
        var query = Filter(q, actionFilter, from, to);
        if (await query.CountAsync() > 10000) { TempData["ErrorMessage"] = "Vui lòng thu hẹp bộ lọc để xuất tối đa 10.000 dòng."; return RedirectToAction(nameof(Index), new { q, actionFilter, from, to }); }
        var logs = await query.OrderByDescending(l => l.Timestamp).ThenByDescending(l => l.Id).ToListAsync();
        var rows = new List<string[]> { new[] { "Thời gian (UTC+7)", "Thao tác", "Tài khoản", "Nội dung", "IP" } };
        rows.AddRange(logs.Select(l => new[] { l.Timestamp.AddHours(7).ToString("yyyy-MM-dd HH:mm:ss"), l.Action, l.Actor, l.Description, l.IpAddress }));
        return File(AdminSpreadsheet.Create(rows), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"IGMS-NhatKy-{DateTime.UtcNow:yyyyMMdd-HHmm}.xlsx");
    }
}
