using IGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace IGMS.Persistence;

public static class AlertNotificationQueries
{
    public static async Task<IReadOnlyList<string>> AddAlertWithNotificationsAsync(
        this IGMSDbContext db, AlertLog alert, CancellationToken cancellationToken)
    {
        var recipientIds = await db.GetAlertRecipientIdsAsync(alert.GardenId, alert.ParcelId, alert.AlertType, cancellationToken);

        db.AlertLogs.Add(alert);
        foreach (var userId in recipientIds)
        {
            db.AlertNotifications.Add(new AlertNotification { UserId = userId, Alert = alert });
        }
        return recipientIds;
    }

    public static IQueryable<AlertNotification> NotificationsVisibleTo(this IGMSDbContext db, string userId)
        => db.AlertNotifications.Where(notification => notification.UserId == userId
            && (from alert in db.AlertLogs
                join garden in db.Gardens on alert.GardenId equals garden.Id
                from user in db.Users
                join membership in db.UserRoles on user.Id equals membership.UserId
                join role in db.Roles on membership.RoleId equals role.Id
                where alert.Id == notification.AlertLogId && !alert.IsDeleted && !garden.IsDeleted
                where user.Id == userId && user.IsActive && !user.RequiresAccountActivation
                where (role.Name == "SystemAdmin" && alert.AlertType == "DeviceOffline")
                    || (role.Name == "Farmer" && user.AssignedGardenId == garden.Id
                        && (!db.ParcelAccessEnabled || db.EffectiveParcelAssignments().Any(a => a.FarmerId == user.Id && a.ParcelId == alert.ParcelId)))
                    || (role.Name == "FarmManager"
                        && db.GardenManagerAssignments.Any(a => a.GardenId == garden.Id && a.ManagerUserId == user.Id && a.EndedAt == null))
                select alert.Id).Any());

    public static async Task<IReadOnlyList<string>> GetAlertRecipientIdsAsync(
        this IGMSDbContext db, int gardenId, int? parcelId, string alertType, CancellationToken cancellationToken)
    {
        return await (
            from garden in db.Gardens
            where garden.Id == gardenId && !garden.IsDeleted
            from user in db.Users
            join membership in db.UserRoles on user.Id equals membership.UserId
            join role in db.Roles on membership.RoleId equals role.Id
            where user.IsActive && !user.RequiresAccountActivation
            where (role.Name == "SystemAdmin" && alertType == "DeviceOffline")
                || (role.Name == "Farmer" && user.AssignedGardenId == garden.Id
                    && (!db.ParcelAccessEnabled || db.EffectiveParcelAssignments().Any(a => a.FarmerId == user.Id && a.ParcelId == parcelId)))
                || (role.Name == "FarmManager"
                    && db.GardenManagerAssignments.Any(a => a.GardenId == garden.Id && a.ManagerUserId == user.Id && a.EndedAt == null))
            select user.Id).Distinct().ToListAsync(cancellationToken);
    }
}
