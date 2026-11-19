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

    /// <summary>
    /// Single source of truth for a FarmManager's scope: gardens with an active GardenManagerAssignment,
    /// or fallback created-by / assigned garden.
    /// </summary>
    public static IQueryable<Garden> ManagedGardens(this IGMSDbContext db, string? userId) =>
        db.Gardens.Where(g => !g.IsDeleted && userId != null && db.ActiveRoleMembers("FarmManager").Contains(userId) &&
            (db.GardenManagerAssignments.Any(a => a.GardenId == g.Id && a.ManagerUserId == userId && a.EndedAt == null)
             || g.CreatedBy == userId || db.Users.Any(u => u.Id == userId && u.AssignedGardenId == g.Id)));

    public static IQueryable<GardenManagerAssignment> ActiveManagerAssignments(this IGMSDbContext db) =>
        db.GardenManagerAssignments.Where(a => a.EndedAt == null && !a.Garden.IsDeleted);

    /// <summary>Active Farmer accounts (each belongs to at most one garden through AssignedGardenId).</summary>
    public static IQueryable<ApplicationUser> ActiveFarmers(this IGMSDbContext db) =>
        db.Users.Where(u => db.ActiveRoleMembers("Farmer").Contains(u.Id));

    public static IQueryable<ParcelAssignment> EffectiveParcelAssignments(this IGMSDbContext db) =>
        db.ParcelAssignments.Where(a => a.EndedAt == null && !a.Parcel.IsDeleted && !a.Parcel.Garden.IsDeleted &&
            a.Farmer.AssignedGardenId == a.Parcel.GardenId && db.ActiveRoleMembers("Farmer").Contains(a.FarmerId));

    public static IQueryable<Parcel> FarmerParcels(this IGMSDbContext db, string? userId) =>
        db.EffectiveParcelAssignments().Where(a => a.FarmerId == userId).Select(a => a.Parcel);
}
