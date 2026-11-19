using Microsoft.Extensions.Logging;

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

#if DEBUG
		builder.Logging.AddDebug();
#endif

#if ANDROID
		var apiBaseUri = new Uri("https://igms-webapi.onrender.com/");
#else
        var apiBaseUri = new Uri("http://localhost:5033/");
#endif

        builder.Services.AddSingleton(new HttpClient
        {
            BaseAddress = apiBaseUri
        });

        builder.Services.AddSingleton<Services.AuthService>();
        builder.Services.AddSingleton<Services.TelemetryHubService>();
        builder.Services.AddSingleton<Services.TelemetryService>();
        builder.Services.AddSingleton<Services.FarmerService>();
        builder.Services.AddSingleton<Services.ManagementService>();
        builder.Services.AddSingleton<AppShell>();
        builder.Services.AddSingleton<MainPage>();

        return builder.Build();
	}
}
