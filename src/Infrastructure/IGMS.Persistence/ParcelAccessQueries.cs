using IGMS.Domain.Entities;

namespace IGMS.Persistence;

public static class ParcelAccessQueries
{
    public static IQueryable<string> ActiveRoleMembers(this IGMSDbContext db, string roleName) =>
        from user in db.Users
        join membership in db.UserRoles on user.Id equals membership.UserId
        join role in db.Roles on membership.RoleId equals role.Id
        where role.Name == roleName && user.IsActive && !user.RequiresAccountActivation
        select user.Id;

    public static IQueryable<Garden> ManagedGardens(this IGMSDbContext db, string? userId) =>
        db.Gardens.Where(g => !g.IsDeleted && db.ActiveRoleMembers("FarmManager").Contains(userId!) &&
            (g.CreatedBy == userId || db.Users.Any(u => u.Id == userId && u.AssignedGardenId == g.Id)));

    public static IQueryable<ParcelAssignment> EffectiveParcelAssignments(this IGMSDbContext db) =>
        db.ParcelAssignments.Where(a => a.EndedAt == null && !a.Parcel.IsDeleted && !a.Parcel.Garden.IsDeleted &&
            a.Farmer.AssignedGardenId == a.Parcel.GardenId && db.ActiveRoleMembers("Farmer").Contains(a.FarmerId));

    public static IQueryable<Parcel> FarmerParcels(this IGMSDbContext db, string? userId) =>
        db.EffectiveParcelAssignments().Where(a => a.FarmerId == userId).Select(a => a.Parcel);
}
