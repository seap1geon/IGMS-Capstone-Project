using Microsoft.AspNetCore.Identity;

namespace IGMS.Domain.Entities;

/// <summary>
/// Application role entity extending ASP.NET Core Identity.
/// Predefined roles: SystemAdmin, FarmManager, Farmer.
/// </summary>
public class ApplicationRole : IdentityRole
{
    public string? Description { get; set; }
}
