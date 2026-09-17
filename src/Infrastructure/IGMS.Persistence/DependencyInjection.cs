using IGMS.Application.Interfaces;
using IGMS.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace IGMS.Persistence;

/// <summary>
/// Registers Persistence layer services (DbContext, repositories) into the DI container.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddPersistenceServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<IGMSDbContext>(options =>
            options.UseSqlServer(
                configuration.GetConnectionString("IGMSDatabase"),
                sqlOptions => sqlOptions.MigrationsAssembly(typeof(IGMSDbContext).Assembly.FullName)));

        // Register repositories
        services.AddScoped<ITelemetryRepository, TelemetryRepository>();

        return services;
    }
}
