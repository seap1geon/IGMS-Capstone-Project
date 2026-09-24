using IGMS.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace IGMS.Persistence;

/// <summary>
/// Seeds the default SystemAdmin account on application startup.
/// Ensures there is always at least one admin to bootstrap the system.
/// </summary>
public static class DatabaseSeeder
{
    public static async Task SeedDefaultAdminAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<IGMSDbContext>>();
        var configuration = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();

        var adminEmail = configuration["DefaultAdmin:Email"] ?? "admin@igms.local";
        var adminPassword = configuration["DefaultAdmin:Password"];

        if (string.IsNullOrEmpty(adminPassword))
        {
            logger.LogWarning("Default admin password is not configured in appsettings. Skipping seed.");
            return;
        }

        var existingAdmin = await userManager.FindByEmailAsync(adminEmail);
        if (existingAdmin != null)
        {
            logger.LogInformation("Default admin account already exists. Skipping seed.");
            return;
        }

        var adminUser = new ApplicationUser
        {
            UserName = adminEmail,
            Email = adminEmail,
            FullName = "System Administrator",
            IsActive = true,
            EmailConfirmed = true,
            CreatedAt = DateTime.UtcNow
        };

        var result = await userManager.CreateAsync(adminUser, adminPassword);
        if (result.Succeeded)
        {
            await userManager.AddToRoleAsync(adminUser, "SystemAdmin");
            logger.LogInformation("Default SystemAdmin account seeded with email: {Email}", adminEmail);
        }
        else
        {
            var errors = string.Join("; ", result.Errors.Select(e => e.Description));
            logger.LogError("Failed to seed default admin: {Errors}", errors);
        }
    }
}
