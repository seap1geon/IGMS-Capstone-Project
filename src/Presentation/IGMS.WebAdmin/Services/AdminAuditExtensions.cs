using IGMS.Domain.Entities;
using IGMS.Persistence;
namespace IGMS.WebAdmin.Services;
public static class AdminAuditExtensions
{
    public static async Task RecordAuditAsync(this HttpContext http, string action, string actor, string description, string? ipAddress = null)
    {
        var db = http.RequestServices.GetRequiredService<IGMSDbContext>();
        db.AdminAuditLogs.Add(new AdminAuditLog { Action = action, Actor = actor,
            Description = description, IpAddress = ipAddress ?? http.Connection.RemoteIpAddress?.ToString() ?? "Unknown" });
        await db.SaveChangesAsync();
    }
}
