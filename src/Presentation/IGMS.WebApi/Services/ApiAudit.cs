using System.Security.Claims;
using IGMS.Domain.Entities;
using IGMS.Persistence;

namespace IGMS.WebApi.Services;

internal static class ApiAudit
{
    // Add before the mutation's SaveChanges so both are committed atomically.
    public static void Add(IGMSDbContext db, HttpContext http, string action, string description)
    {
        db.AdminAuditLogs.Add(new AdminAuditLog
        {
            Action = action,
            Actor = http.User.FindFirstValue(ClaimTypes.Email) ?? http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "Unknown",
            Description = description,
            IpAddress = http.Connection.RemoteIpAddress?.ToString() ?? "Unknown"
        });
    }
}
