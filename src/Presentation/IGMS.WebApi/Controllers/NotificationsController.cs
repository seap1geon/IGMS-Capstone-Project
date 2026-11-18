using System.Globalization;
using System.Security.Claims;
using IGMS.Application.DTOs;
using IGMS.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IGMS.WebApi.Controllers;

[ApiController]
[Authorize(Roles = "SystemAdmin,FarmManager,Farmer")]
[Route("api/notifications")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class NotificationsController(IGMSDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<NotificationPage>> List(int page = 1, int pageSize = 10, CancellationToken ct = default,
        bool criticalUnread = false, long? afterId = null, bool unreadOnly = false, long? throughId = null)
    {
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not { Length: > 0 } userId) return Unauthorized();

        pageSize = Math.Clamp(pageSize, 1, 50);
        var query = db.NotificationsVisibleTo(userId).AsNoTracking();
        if (unreadOnly || criticalUnread)
            query = query.Where(n => n.ReadAt == null);
        if (criticalUnread)
            query = query.Where(n => n.Alert.Severity == "Critical");
        if (afterId.HasValue)
            query = query.Where(n => n.AlertLogId > afterId.Value);
        if (throughId.HasValue)
            query = query.Where(n => n.AlertLogId <= throughId.Value);

        var total = await query.CountAsync(ct);
        page = Math.Clamp(page, 1, total == 0 ? 1 : (total - 1) / pageSize + 1);

        var ordered = unreadOnly && afterId.HasValue
            ? query.OrderByDescending(n => n.Alert.Severity == "Critical").ThenByDescending(n => n.AlertLogId)
            : query.OrderByDescending(n => n.AlertLogId);
        var rows = await ordered
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(n => new
            {
                n.AlertLogId, n.Alert.GardenId, GardenName = n.Alert.Garden.Name,
                DeviceRecordId = db.Devices
                    .Where(d => !d.IsDeleted && d.GardenId == n.Alert.GardenId && d.DeviceCode == n.Alert.DeviceId)
                    .Select(d => (int?)d.Id).FirstOrDefault(),
                n.Alert.DeviceId, n.Alert.AlertType, n.Alert.Message, n.Alert.Severity,
                n.Alert.TriggeredAt, n.ReadAt,
                n.Alert.IsAcknowledged, n.Alert.AcknowledgedAt
            }).ToListAsync(ct);

        var items = rows.Select(n => new NotificationDto(n.AlertLogId.ToString(CultureInfo.InvariantCulture),
            n.GardenId, n.GardenName, n.DeviceRecordId, n.DeviceId, n.AlertType, n.Message, n.Severity,
            DateTime.SpecifyKind(n.TriggeredAt, DateTimeKind.Utc),
            n.ReadAt is DateTime readAt ? DateTime.SpecifyKind(readAt, DateTimeKind.Utc) : null,
            n.IsAcknowledged,
            n.AcknowledgedAt is DateTime ackAt ? DateTime.SpecifyKind(ackAt, DateTimeKind.Utc) : null)).ToList();
        return Ok(new NotificationPage(items, page, pageSize, total));
    }

    [HttpGet("unread-count")]
    public async Task<IActionResult> UnreadCount(CancellationToken ct)
    {
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not { Length: > 0 } userId) return Unauthorized();
        var summary = await db.NotificationsVisibleTo(userId)
            .GroupBy(_ => 1)
            .Select(group => new
            {
                Count = group.Count(n => n.ReadAt == null),
                CriticalCount = group.Count(n => n.ReadAt == null && n.Alert.Severity == "Critical"),
                TotalCount = group.Count(),
                LatestId = group.Max(n => n.AlertLogId)
            })
            .FirstOrDefaultAsync(ct);
        return Ok(new
        {
            count = summary?.Count ?? 0,
            criticalCount = summary?.CriticalCount ?? 0,
            totalCount = summary?.TotalCount ?? 0,
            latestId = (summary?.LatestId ?? 0).ToString(CultureInfo.InvariantCulture)
        });
    }

    [HttpPost("{id:long}/read")]
    public async Task<IActionResult> MarkRead(long id, CancellationToken ct)
    {
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not { Length: > 0 } userId) return Unauthorized();
        var query = db.NotificationsVisibleTo(userId).Where(n => n.AlertLogId == id);
        var now = DateTime.UtcNow;
        var updated = await query.Where(n => n.ReadAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(n => n.ReadAt, (DateTime?)now), ct);
        return updated > 0 || await query.AnyAsync(ct) ? NoContent() : NotFound();
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllRead(CancellationToken ct)
    {
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not { Length: > 0 } userId) return Unauthorized();
        var now = DateTime.UtcNow;
        await db.NotificationsVisibleTo(userId).Where(n => n.ReadAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(n => n.ReadAt, (DateTime?)now), ct);
        return NoContent();
    }
}
