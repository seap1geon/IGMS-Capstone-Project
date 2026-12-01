namespace IGMS.MobileApp;

public partial class App : Application
{
	public App(MainPage loginPage, Services.AuthService auth, Services.FarmerService farmer, Services.TelemetryHubService telemetry)
	{
		InitializeComponent();
		UserAppTheme = Preferences.Default.Get("igms-dark-mode", false) ? AppTheme.Dark : AppTheme.Light;

		MainPage = MobileNavigation.CreateRoot(new StartupPage(auth, farmer, telemetry, loginPage));
		RequestedThemeChanged += (_, args) => MainThread.BeginInvokeOnMainThread(
			() => Services.MobileThemeStyler.ApplyToApplication(args.RequestedTheme));
	}
}
