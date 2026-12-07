using Microsoft.Extensions.Logging;
#if ANDROID
using Microsoft.Maui.LifecycleEvents;
using Plugin.Firebase.Core.Platforms.Android;
#endif

namespace IGMS.MobileApp;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
				fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
			});

#if ANDROID
		builder.ConfigureLifecycleEvents(events =>
			events.AddAndroid(android => android.OnCreate((activity, _) => CrossFirebase.Initialize(activity))));
#endif

#if DEBUG
		builder.Logging.AddDebug();
#endif

		// Debug: WebApi local (10.0.2.2 trên máy ảo Android, localhost trên Windows/iOS).
		// Release: WebApi đã deploy. Có thể đổi trong ứng dụng (FarmManager → Thêm → Máy chủ API).
		var apiBaseUri = Services.ApiEndpoint.Resolve();

        builder.Services.AddSingleton(new HttpClient
        {
            BaseAddress = apiBaseUri
        });

        builder.Services.AddSingleton<Services.AuthService>();
        builder.Services.AddSingleton<Services.PushRegistrationService>();
        builder.Services.AddSingleton<Services.TelemetryHubService>();
        builder.Services.AddSingleton<Services.NotificationHubService>();
        builder.Services.AddSingleton<Services.TelemetryService>();
        builder.Services.AddSingleton<Services.FarmerService>();
        builder.Services.AddSingleton<Services.ManagementService>();
        builder.Services.AddSingleton<Services.FarmManagerApi>();
        builder.Services.AddSingleton<AppShell>();
        builder.Services.AddSingleton<MainPage>();

        return builder.Build();
	}
}
