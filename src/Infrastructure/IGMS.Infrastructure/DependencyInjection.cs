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
        services.AddHostedService<DemoTelemetryService>();
        services.AddSingleton(TimeProvider.System);
        services.AddOptions<IrrigationOptions>().BindConfiguration("Irrigation")
            .Validate(o => o.MaxDurationSeconds is >= 1 and <= 2700 && o.AckTimeoutSeconds is >= 5 and <= 300,
                "Irrigation duration must be 1–2700 and ACK timeout 5–300 seconds.").ValidateOnStart();
        services.AddScoped<IIrrigationCommandService, IrrigationCommandService>();
        services.AddHostedService<IrrigationTimeoutService>();
        services.AddHostedService<DeviceOfflineMonitorService>();

        // Chính sách tưới sâm Ngọc Linh: đổi quy tắc theo giai đoạn và tự dừng tưới để phòng bệnh.
        services.AddScoped<IGinsengIrrigationService, GinsengIrrigationService>();
        services.AddHostedService<GinsengIrrigationBackgroundService>();

        // Register environmental threshold evaluation used after telemetry persistence.
        services.AddScoped<IAlertService, AlertService>();
        services.AddSingleton<NotificationUpdates>();

        // Register Authentication service
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IAccountInvitationService, AccountInvitationService>();
        services.AddScoped<IGardenStaffService, GardenStaffService>();
        services.AddScoped<IStaffNotificationService, StaffNotificationService>();
        services.AddScoped<IParcelDiseaseService, ParcelDiseaseService>();
        services.AddScoped<IManagerReportService, ManagerReportService>();

        // Register Email service
        services.AddScoped<IEmailSender, SmtpEmailSender>();

        // Register Refresh Token cleanup background service
        services.AddHostedService<TokenCleanupBackgroundService>();

        return services;
    }
}

