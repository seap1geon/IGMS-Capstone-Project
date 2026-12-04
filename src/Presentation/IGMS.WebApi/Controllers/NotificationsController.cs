using System.Globalization;
using System.Security.Claims;
using IGMS.Application.DTOs;
using IGMS.Domain.Entities;
using IGMS.Infrastructure.Services;
using IGMS.Persistence;
using IGMS.WebApi.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IGMS.WebApi.Controllers;

[ApiController]
[Authorize(Roles = "SystemAdmin,FarmManager,Farmer")]
[Route("api/notifications")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class NotificationsController(IGMSDbContext db, NotificationUpdates? notificationUpdates = null) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<NotificationPage>> List(int page = 1, int pageSize = 10, CancellationToken ct = default,
        bool criticalUnread = false, long? afterId = null)
    {
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not { Length: > 0 } userId) return Unauthorized();

        pageSize = Math.Clamp(pageSize, 1, 50);
        var query = db.NotificationsVisibleTo(userId).AsNoTracking();
        if (criticalUnread)
            query = query.Where(n => n.ReadAt == null && !n.Alert.IsAcknowledged && n.Alert.Severity == "Critical");
        if (afterId.HasValue)
            query = query.Where(n => n.AlertLogId > afterId.Value);

        if (criticalUnread || afterId.HasValue)
        {
            var criticalTotal = await query.CountAsync(ct);
            page = Math.Clamp(page, 1, criticalTotal == 0 ? 1 : (criticalTotal - 1) / pageSize + 1);
            var criticalRows = await query.OrderByDescending(n => n.AlertLogId)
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

            var criticalItems = criticalRows.Select(n => new NotificationDto(n.AlertLogId.ToString(CultureInfo.InvariantCulture),
                n.GardenId, n.GardenName, n.DeviceRecordId, n.DeviceId, n.AlertType, n.Message, n.Severity,
                DateTime.SpecifyKind(n.TriggeredAt, DateTimeKind.Utc),
                n.ReadAt is DateTime readAt ? DateTime.SpecifyKind(readAt, DateTimeKind.Utc) : null,
                n.IsAcknowledged,
                n.AcknowledgedAt is DateTime ackAt ? DateTime.SpecifyKind(ackAt, DateTimeKind.Utc) : null)).ToList();
            return Ok(new NotificationPage(criticalItems, page, pageSize, criticalTotal));
        }

        var staffQuery = db.StaffNotifications.AsNoTracking()
            .Where(n => n.UserId == userId);

        var alertTotal = await query.CountAsync(ct);
        var staffTotal = await staffQuery.CountAsync(ct);
        var total = alertTotal + staffTotal;
        page = Math.Clamp(page, 1, total == 0 ? 1 : (total - 1) / pageSize + 1);
        var take = page * pageSize;

        var rows = await query.OrderByDescending(n => n.Alert.TriggeredAt).ThenByDescending(n => n.AlertLogId)
            .Take(take)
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

        var staffRows = await staffQuery.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
            .Take(take)
            .Select(n => new
            {
                n.Id,
                n.GardenId,
                GardenName = n.Garden.Name,
                n.Type,
                n.Message,
                n.Severity,
                n.CreatedAt,
                n.ReadAt
            }).ToListAsync(ct);

        var combined = rows.Select(n => new NotificationDto(
                n.AlertLogId.ToString(CultureInfo.InvariantCulture),
                n.GardenId, n.GardenName, n.DeviceRecordId, n.DeviceId, n.AlertType, n.Message, n.Severity,
                DateTime.SpecifyKind(n.TriggeredAt, DateTimeKind.Utc),
                n.ReadAt is DateTime readAt ? DateTime.SpecifyKind(readAt, DateTimeKind.Utc) : null,
                n.IsAcknowledged,
                n.AcknowledgedAt is DateTime ackAt ? DateTime.SpecifyKind(ackAt, DateTimeKind.Utc) : null))
            .Concat(staffRows.Select(s => new NotificationDto(
                (-s.Id).ToString(CultureInfo.InvariantCulture),
                s.GardenId, s.GardenName, null, null, s.Type, s.Message, s.Severity,
                DateTime.SpecifyKind(s.CreatedAt, DateTimeKind.Utc),
                s.ReadAt is DateTime readAt ? DateTime.SpecifyKind(readAt, DateTimeKind.Utc) : null,
                true, null)))
            .OrderByDescending(x => x.TriggeredAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        return Ok(new NotificationPage(combined, page, pageSize, total));
    }

    [HttpGet("unread-count")]
    public async Task<IActionResult> UnreadCount(CancellationToken ct)
    {
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not { Length: > 0 } userId) return Unauthorized();
        var alertUnread = await db.NotificationsVisibleTo(userId).CountAsync(n => n.ReadAt == null, ct);
        var staffUnread = await db.StaffNotifications.CountAsync(n => n.UserId == userId && n.ReadAt == null, ct);
        return Ok(new { count = alertUnread + staffUnread });
    }

    [HttpPost("{id:long}/read")]
    public async Task<IActionResult> MarkRead(long id, CancellationToken ct)
    {
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not { Length: > 0 } userId) return Unauthorized();
        var now = DateTime.UtcNow;
        if (id < 0)
        {
            var staffId = -id;
            var staffQuery = db.StaffNotifications.Where(n => n.UserId == userId && n.Id == staffId);
            var staffUpdated = await staffQuery.Where(n => n.ReadAt == null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(n => n.ReadAt, (DateTime?)now), ct);
            return staffUpdated > 0 || await staffQuery.AnyAsync(ct) ? NoContent() : NotFound();
        }

        var query = db.NotificationsVisibleTo(userId).Where(n => n.AlertLogId == id);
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
        await db.StaffNotifications.Where(n => n.UserId == userId && n.ReadAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(n => n.ReadAt, (DateTime?)now), ct);
        return NoContent();
    }

    public sealed record ScopeChangedBroadcastRequest(
        IReadOnlyList<string>? UserIds,
        IReadOnlyList<int>? ParcelIds,
        string Reason,
        string Message,
        bool ForceLogout = false);

    [HttpPost("scope-changed")]
    [Authorize(Roles = "SystemAdmin,FarmManager")]
    public async Task<IActionResult> BroadcastScopeChanged([FromBody] ScopeChangedBroadcastRequest request, CancellationToken ct)
    {
        if (notificationUpdates is null) return NoContent();
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actorId)) return Unauthorized();

        var isAdmin = User.IsInRole("SystemAdmin");
        var recipients = new HashSet<string>(StringComparer.Ordinal);

        if (request.UserIds is { Count: > 0 })
        {
            var requestedIds = request.UserIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList();
            if (isAdmin)
            {
                foreach (var id in requestedIds) recipients.Add(id);
            }
            else
            {
                // FarmManager chỉ được gửi tín hiệu cập nhật đến tài khoản Farmer (không gửi tới Admin hoặc FarmManager khác).
                var allowedFarmerIds = await db.UserRoles.AsNoTracking()
                    .Join(db.Roles.AsNoTracking().Where(r => r.Name == "Farmer"), ur => ur.RoleId, r => r.Id, (ur, _) => ur.UserId)
                    .Where(id => requestedIds.Contains(id))
                    .ToListAsync(ct);
                foreach (var id in allowedFarmerIds) recipients.Add(id);
            }
        }

        if (request.ParcelIds is { Count: > 0 })
        {
            var parcelIds = request.ParcelIds.Distinct().ToList();
            var parcelQuery = db.Parcels.AsNoTracking().Where(p => !p.IsDeleted && parcelIds.Contains(p.Id));
            if (!isAdmin)
            {
                var managedGardenIds = db.ManagedGardens(actorId).Select(g => g.Id);
                parcelQuery = parcelQuery.Where(p => managedGardenIds.Contains(p.GardenId));
            }
            var allowedParcelIds = parcelQuery.Select(p => p.Id);
            var assignedFarmers = await db.ParcelAssignments.AsNoTracking()
                .Where(a => a.EndedAt == null && allowedParcelIds.Contains(a.ParcelId))
                .Select(a => a.FarmerId)
                .Distinct()
                .ToListAsync(ct);
            foreach (var id in assignedFarmers) recipients.Add(id);
        }

        recipients.Remove(actorId);
        if (recipients.Count > 0)
        {
            await notificationUpdates.PublishScopeChangedAsync(
                recipients.ToList(),
                request.Reason,
                request.Message,
                isAdmin && request.ForceLogout);
        }

        return NoContent();
    }

    [HttpPut("devices/{installationId:guid}")]
    public async Task<IActionResult> RegisterDevice(Guid installationId,
        [FromBody] PushDeviceRegistrationRequest request, CancellationToken ct)
    {
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not { Length: > 0 } userId)
            return Unauthorized();

        var platform = request.Platform.Trim();
        if (!platform.Equals("Android", StringComparison.OrdinalIgnoreCase) &&
            !platform.Equals("iOS", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { message = "Platform must be Android or iOS." });

        var token = request.PushToken.Trim();
        if (token.Length == 0)
            return BadRequest(new { message = "Push token is required." });

        var normalizedInstallationId = installationId.ToString("D");
        var now = DateTime.UtcNow;
        var device = await db.PushDevices.SingleOrDefaultAsync(
            item => item.InstallationId == normalizedInstallationId, ct);

        if (device is null)
        {
            device = new PushDevice
            {
                InstallationId = normalizedInstallationId,
                UserId = userId,
                CreatedAt = now
            };
            db.PushDevices.Add(device);
        }

        // Re-registering an installation refreshes its token and binds it to the current account.
        device.UserId = userId;
        device.Platform = platform.Equals("iOS", StringComparison.OrdinalIgnoreCase) ? "iOS" : "Android";
        device.PushToken = token;
        device.UpdatedAt = now;
        device.IsActive = true;

        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("devices/{installationId:guid}")]
    public async Task<IActionResult> UnregisterDevice(Guid installationId, CancellationToken ct)
    {
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not { Length: > 0 } userId)
            return Unauthorized();

        var normalizedInstallationId = installationId.ToString("D");
        var device = await db.PushDevices.SingleOrDefaultAsync(
            item => item.InstallationId == normalizedInstallationId && item.UserId == userId, ct);
        if (device is null) return NoContent();

        device.IsActive = false;
        device.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }
}
