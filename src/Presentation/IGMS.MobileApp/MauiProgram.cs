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
        builder.Services.AddSingleton(new HttpClient
        {
            BaseAddress = new Uri("http://10.0.2.2:5033/")
        });

        builder.Services.AddSingleton<Services.AuthService>();
        builder.Services.AddSingleton<Services.TelemetryService>();
        builder.Services.AddSingleton<Services.FarmerService>();
        builder.Services.AddSingleton<Services.ManagementService>();
        builder.Services.AddSingleton<MainPage>();

        return builder.Build();
	}
}
