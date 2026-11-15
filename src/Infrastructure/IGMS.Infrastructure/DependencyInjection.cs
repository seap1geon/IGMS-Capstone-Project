using IGMS.Application.Interfaces;
using IGMS.Infrastructure.Services;
using IGMS.Infrastructure.Hubs;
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
        services.AddSingleton<TelemetrySubscriptions>();
        services.AddHostedService<MqttTelemetryConsumerService>();
        services.AddHostedService<DeviceOfflineMonitorService>();

        // Register environmental threshold evaluation used after telemetry persistence.
        services.AddScoped<IAlertService, AlertService>();
        services.AddSingleton<NotificationUpdates>();

        // Register Authentication service
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IAccountInvitationService, AccountInvitationService>();

        // Register Email service
        services.AddScoped<IEmailSender, SmtpEmailSender>();

        // Register Refresh Token cleanup background service
        services.AddHostedService<TokenCleanupBackgroundService>();

        return services;
    }
}

