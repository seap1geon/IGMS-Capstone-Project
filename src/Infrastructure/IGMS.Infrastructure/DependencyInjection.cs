using IGMS.Application.Interfaces;
using IGMS.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;

namespace IGMS.Infrastructure;

/// <summary>
/// Registers Infrastructure layer services (MQTT, SignalR, Auth) into the DI container.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructureServices(this IServiceCollection services)
    {
        // Register MQTT publisher as singleton (maintains persistent connection)
        services.AddSingleton<IMqttService, MqttPublisherService>();

        // Register MQTT consumer as hosted background service
        services.AddHostedService<MqttTelemetryConsumerService>();

        // Register Authentication service
        services.AddScoped<IAuthService, AuthService>();

        return services;
    }
}

