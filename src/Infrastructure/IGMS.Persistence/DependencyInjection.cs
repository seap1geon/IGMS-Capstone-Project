using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using IGMS.Persistence.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace IGMS.Persistence;

/// <summary>
/// Registers Persistence layer services (DbContext, Identity, repositories) into the DI container.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddPersistenceServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<IGMSDbContext>(options =>
            options.UseSqlServer(
                configuration.GetConnectionString("IGMSDatabase"),
                sqlOptions => sqlOptions.MigrationsAssembly(typeof(IGMSDbContext).Assembly.FullName)));

        // ASP.NET Core Identity
        services.AddIdentity<ApplicationUser, ApplicationRole>(options =>
        {
            // Password policy
            options.Password.RequireDigit = true;
            options.Password.RequireLowercase = true;
            options.Password.RequireUppercase = true;
            options.Password.RequireNonAlphanumeric = false;
            options.Password.RequiredLength = 6;

            // Lockout settings
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.AllowedForNewUsers = true;

            // User settings
            options.User.RequireUniqueEmail = true;
        })
        .AddEntityFrameworkStores<IGMSDbContext>()
        .AddErrorDescriber<VietnameseIdentityErrorDescriber>()
        .AddDefaultTokenProviders();

        // Register repositories
        services.AddScoped<ITelemetryRepository, TelemetryRepository>();

        return services;
    }
}

