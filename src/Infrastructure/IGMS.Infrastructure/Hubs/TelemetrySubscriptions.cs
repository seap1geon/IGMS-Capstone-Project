using System.Collections.Concurrent;
using System.Security.Claims;
using IGMS.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IGMS.Infrastructure.Hubs;

public sealed class TelemetrySubscriptions
{
    private readonly ConcurrentDictionary<string, Subscription> _connections = new();

    public void Connect(string connectionId, ClaimsPrincipal user)
    {
        if (user.FindFirstValue(ClaimTypes.NameIdentifier) is string userId)
            _connections[connectionId] = new(userId, user);
    }

    public void Disconnect(string connectionId) => _connections.TryRemove(connectionId, out _);

    public void Join(string connectionId, int gardenId)
    {
        if (_connections.TryGetValue(connectionId, out var subscription))
            subscription.Gardens.TryAdd(gardenId, 0);
    }

    public void Leave(string connectionId, int gardenId)
    {
        if (_connections.TryGetValue(connectionId, out var subscription))
            subscription.Gardens.TryRemove(gardenId, out _);
    }

    public async Task<IReadOnlyList<string>> GetRecipientsAsync(IGMSDbContext db, int gardenId, int? parcelId, CancellationToken ct = default)
    {
        var candidates = _connections.Where(entry => entry.Value.Gardens.ContainsKey(gardenId)).ToArray();
        if (candidates.Length == 0) return [];

        var userIds = candidates.Select(entry => entry.Value.UserId).Distinct().ToArray();
        var eligible = (await EligibleUsers(db, gardenId, parcelId, db.ParcelAccessEnabled, userIds).ToListAsync(ct)).ToLookup(access => access.UserId);

        return candidates.Where(entry => eligible[entry.Value.UserId].Any(access => Matches(entry.Value.User, access)))
            .Select(entry => entry.Key).ToArray();
    }

    public static async Task<bool> CanJoinAsync(IGMSDbContext db, ClaimsPrincipal user, int gardenId, CancellationToken ct)
    {
        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return false;
        var eligible = await EligibleUsers(db, gardenId, null, false, [userId]).ToListAsync(ct);
        return eligible.Any(access => Matches(user, access));
    }

    private static bool Matches(ClaimsPrincipal user, GardenAccess access) =>
        user.IsInRole(access.Role) && user.FindFirstValue("security_stamp") == access.SecurityStamp;

    private static IQueryable<GardenAccess> EligibleUsers(IGMSDbContext db, int gardenId, int? parcelId, bool enforce, string[] userIds)
    {
        var assignments = db.EffectiveParcelAssignments();
        return from garden in db.Gardens
               where garden.Id == gardenId && !garden.IsDeleted
               from user in db.Users
               join membership in db.UserRoles on user.Id equals membership.UserId
               join role in db.Roles on membership.RoleId equals role.Id
               where userIds.Contains(user.Id) && user.IsActive && !user.RequiresAccountActivation
               where role.Name == "SystemAdmin"
                   || (role.Name == "FarmManager" && (db.GardenManagerAssignments.Any(a => a.GardenId == garden.Id && a.ManagerUserId == user.Id && a.EndedAt == null) || user.AssignedGardenId == garden.Id || garden.CreatedBy == user.Id))
                   || (role.Name == "Farmer" && user.AssignedGardenId == garden.Id
                       && (!enforce || assignments.Any(a => a.FarmerId == user.Id && a.ParcelId == parcelId)))
               select new GardenAccess(user.Id, role.Name!, user.SecurityStamp);
    }

    private sealed record Subscription(string UserId, ClaimsPrincipal User)
    {
        public ConcurrentDictionary<int, byte> Gardens { get; } = new();
    }

    private sealed record GardenAccess(string UserId, string Role, string? SecurityStamp);
}
