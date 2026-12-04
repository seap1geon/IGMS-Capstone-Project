using System.Net;
using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using IGMS.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace IGMS.Infrastructure.Services;

/// <inheritdoc cref="IStaffNotificationService"/>
public sealed class StaffNotificationService(
    IGMSDbContext db,
    IEmailSender emailSender,
    IServiceProvider services,
    ILogger<StaffNotificationService> logger) : IStaffNotificationService
{
    public Task NotifyManagerAssignedAsync(int gardenId, string gardenName, string managerUserId, string? actorUserId, string? actorDisplay, CancellationToken ct = default) =>
        SendSingleAsync(
            gardenId,
            managerUserId,
            type: "GardenAssigned",
            severity: "Info",
            inAppMessage: $"Bạn được giao quyền quản lý vườn “{gardenName}”" + FormatActorSuffix(actorDisplay) + ".",
            emailSubject: $"[IGMS] Bạn được giao quản lý vườn {gardenName}",
            emailBody: BuildEmailHtml(
                "Phân công quản lý vườn",
                $"Bạn vừa được giao quyền quản lý vườn <strong>{Encode(gardenName)}</strong>" + FormatActorSuffix(actorDisplay) + ".",
                "Bạn có thể xem vườn, quản lý lô canh tác, thiết bị và nhân sự của vườn này trên hệ thống IGMS."),
            ct);

    public Task NotifyManagerRemovedAsync(int gardenId, string gardenName, string managerUserId, string? actorUserId, string? actorDisplay, CancellationToken ct = default) =>
        SendSingleAsync(
            gardenId,
            managerUserId,
            type: "GardenRemoved",
            severity: "Warning",
            inAppMessage: $"Quyền quản lý vườn “{gardenName}” của bạn đã được thu hồi" + FormatActorSuffix(actorDisplay) + ".",
            emailSubject: $"[IGMS] Thu hồi quyền quản lý vườn {gardenName}",
            emailBody: BuildEmailHtml(
                "Thu hồi quyền quản lý vườn",
                $"Quyền quản lý vườn <strong>{Encode(gardenName)}</strong> của bạn đã được thu hồi" + FormatActorSuffix(actorDisplay) + ".",
                "Bạn sẽ không còn xem hoặc thao tác trên vườn này nữa."),
            ct);

    public async Task NotifyFarmerAssignedAsync(int gardenId, string gardenName, string farmerUserId, string? actorUserId, string? actorDisplay, CancellationToken ct = default)
    {
        var farmer = await db.Users.AsNoTracking()
            .Where(u => u.Id == farmerUserId)
            .Select(u => new { u.Id, u.FullName, u.Email, u.IsActive })
            .SingleOrDefaultAsync(ct);
        if (farmer == null) return;

        var recipients = new List<(string UserId, string? Email, string Type, string Severity, string InApp, string Subject, string Html)>();
        if (farmer.IsActive)
        {
            recipients.Add((
                farmer.Id,
                farmer.Email,
                "GardenAssigned",
                "Info",
                $"Bạn được phân công vào vườn “{gardenName}”" + FormatActorSuffix(actorDisplay) + ".",
                $"[IGMS] Bạn được phân công vào vườn {gardenName}",
                BuildEmailHtml(
                    "Phân công vào vườn",
                    $"Xin chào <strong>{Encode(farmer.FullName)}</strong>, bạn vừa được phân công vào vườn <strong>{Encode(gardenName)}</strong>" + FormatActorSuffix(actorDisplay) + ".",
                    "Quản lý vườn sẽ giao lô canh tác cụ thể cho bạn để theo dõi và vận hành.")));
        }

        var managers = await ActiveManagersAsync(gardenId, actorUserId, ct);
        foreach (var manager in managers)
        {
            recipients.Add((
                manager.UserId,
                manager.Email,
                "StaffAdded",
                "Info",
                $"Nông hộ {farmer.FullName} đã được thêm vào vườn “{gardenName}”" + FormatActorSuffix(actorDisplay) + ".",
                $"[IGMS] Nhân sự mới tại vườn {gardenName}",
                BuildEmailHtml(
                    "Cập nhật nhân sự vườn",
                    $"Nông hộ <strong>{Encode(farmer.FullName)}</strong> ({Encode(farmer.Email ?? string.Empty)}) vừa được thêm vào vườn <strong>{Encode(gardenName)}</strong>" + FormatActorSuffix(actorDisplay) + ".",
                    "Bạn có thể giao lô canh tác cho nông hộ này tại trang Lô canh tác hoặc Nhân sự vườn.")));
        }

        await PersistAndDispatchAsync(gardenId, recipients, ct);
    }

    public async Task NotifyFarmerRemovedAsync(int gardenId, string gardenName, string farmerUserId, int endedParcelCount, string? actorUserId, string? actorDisplay, CancellationToken ct = default)
    {
        var farmer = await db.Users.AsNoTracking()
            .Where(u => u.Id == farmerUserId)
            .Select(u => new { u.Id, u.FullName, u.Email, u.IsActive })
            .SingleOrDefaultAsync(ct);
        if (farmer == null) return;

        var parcelNote = endedParcelCount > 0
            ? $" và kết thúc phân công {endedParcelCount} lô canh tác"
            : string.Empty;

        var recipients = new List<(string UserId, string? Email, string Type, string Severity, string InApp, string Subject, string Html)>();
        if (farmer.IsActive)
        {
            recipients.Add((
                farmer.Id,
                farmer.Email,
                "GardenRemoved",
                "Warning",
                $"Bạn đã được gỡ khỏi vườn “{gardenName}”{parcelNote}" + FormatActorSuffix(actorDisplay) + ".",
                $"[IGMS] Bạn đã rời khỏi vườn {gardenName}",
                BuildEmailHtml(
                    "Thay đổi phân công vườn",
                    $"Bạn vừa được bỏ phân công khỏi vườn <strong>{Encode(gardenName)}</strong>{parcelNote}" + FormatActorSuffix(actorDisplay) + ".",
                    "Nếu có thắc mắc, vui lòng liên hệ quản lý vườn hoặc quản trị viên hệ thống.")));
        }

        var managers = await ActiveManagersAsync(gardenId, actorUserId, ct);
        foreach (var manager in managers)
        {
            recipients.Add((
                manager.UserId,
                manager.Email,
                "StaffRemoved",
                "Warning",
                $"Nông hộ {farmer.FullName} đã rời khỏi vườn “{gardenName}”{parcelNote}" + FormatActorSuffix(actorDisplay) + ".",
                $"[IGMS] Nông hộ rời vườn {gardenName}",
                BuildEmailHtml(
                    "Cập nhật nhân sự vườn",
                    $"Nông hộ <strong>{Encode(farmer.FullName)}</strong> ({Encode(farmer.Email ?? string.Empty)}) đã được bỏ khỏi vườn <strong>{Encode(gardenName)}</strong>{parcelNote}" + FormatActorSuffix(actorDisplay) + ".",
                    "Các lô canh tác liên quan (nếu có) đã được tự động kết thúc phân công.")));
        }

        await PersistAndDispatchAsync(gardenId, recipients, ct);
    }

    private async Task SendSingleAsync(
        int gardenId,
        string userId,
        string type,
        string severity,
        string inAppMessage,
        string emailSubject,
        string emailBody,
        CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking()
            .Where(u => u.Id == userId && u.IsActive)
            .Select(u => new { u.Id, u.Email })
            .SingleOrDefaultAsync(ct);
        if (user == null) return;

        await PersistAndDispatchAsync(
            gardenId,
            [(user.Id, user.Email, type, severity, inAppMessage, emailSubject, emailBody)],
            ct);
    }

    private async Task<List<(string UserId, string? Email)>> ActiveManagersAsync(int gardenId, string? excludeUserId, CancellationToken ct)
    {
        var rows = await db.GardenManagerAssignments.AsNoTracking()
            .Where(a => a.GardenId == gardenId && a.EndedAt == null && a.Manager.IsActive)
            .Where(a => excludeUserId == null || a.ManagerUserId != excludeUserId)
            .Select(a => new { a.ManagerUserId, a.Manager.Email })
            .Distinct()
            .ToListAsync(ct);
        return rows.Select(r => (r.ManagerUserId, r.Email)).ToList();
    }

    private async Task PersistAndDispatchAsync(
        int gardenId,
        IReadOnlyList<(string UserId, string? Email, string Type, string Severity, string InApp, string Subject, string Html)> items,
        CancellationToken ct)
    {
        if (items.Count == 0) return;

        var now = DateTime.UtcNow;
        foreach (var item in items)
        {
            db.StaffNotifications.Add(new StaffNotification
            {
                UserId = item.UserId,
                GardenId = gardenId,
                Type = item.Type,
                Severity = item.Severity,
                Message = item.InApp.Length > 500 ? item.InApp[..500] : item.InApp,
                CreatedAt = now
            });
        }

        await db.SaveChangesAsync(ct);

        var updates = services.GetService<NotificationUpdates>();
        if (updates != null)
        {
            var userIds = items.Select(i => i.UserId).Distinct().ToList();
            await updates.PublishAsync(userIds);
            foreach (var item in items)
            {
                await updates.PublishScopeChangedAsync([item.UserId], item.Type, item.InApp);
            }
        }

        var mails = items
            .Where(item => !string.IsNullOrWhiteSpace(item.Email))
            .Select(item => (Email: item.Email!, item.Subject, item.Html))
            .ToList();
        if (mails.Count == 0) return;

        // Gửi email qua SMTP mất vài giây mỗi thư: chạy nền trong scope riêng để nút "Lưu" của quản trị trả về ngay.
        // Thông báo trong ứng dụng đã được lưu và đẩy realtime ở trên.
        var scopeFactory = services.GetService<IServiceScopeFactory>();
        if (scopeFactory == null)
        {
            await SendMailsAsync(emailSender, mails);
            return;
        }

        _ = Task.Run(async () =>
        {
            using var scope = scopeFactory.CreateScope();
            await SendMailsAsync(scope.ServiceProvider.GetRequiredService<IEmailSender>(), mails);
        });
    }

    private async Task SendMailsAsync(IEmailSender sender, IReadOnlyList<(string Email, string Subject, string Html)> mails)
    {
        foreach (var (email, subject, html) in mails)
        {
            try
            {
                await sender.SendEmailAsync(email, subject, html);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Unable to send staff assignment email to {Email}", email);
            }
        }
    }

    private static string FormatActorSuffix(string? actorDisplay) =>
        string.IsNullOrWhiteSpace(actorDisplay) ? string.Empty : $" bởi {actorDisplay}";

    private static string Encode(string value) => WebUtility.HtmlEncode(value);

    private static string BuildEmailHtml(string title, string leadHtml, string noteText) => $"""
        <div style="font-family:Segoe UI,Arial,sans-serif;max-width:560px;margin:0 auto;padding:24px;border:1px solid #e5e7eb;border-radius:12px;color:#111827">
            <h2 style="margin:0 0 12px;color:#059669;font-size:18px">{Encode(title)}</h2>
            <p style="margin:0 0 12px;line-height:1.6">{leadHtml}</p>
            <p style="margin:0;color:#4b5563;font-size:14px;line-height:1.5">{Encode(noteText)}</p>
        </div>
        """;
}
