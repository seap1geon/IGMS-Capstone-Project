using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public class FarmManagerTabbedPage : RoleTabbedPage
{
    private readonly FarmGardensPage _gardens;
    private readonly FarmParcelsPage _parcels;
    private readonly FarmDevicesPage _devices;
    private readonly FarmTelemetryPage _telemetry;
    private readonly FarmIrrigationPage _irrigation;

    public FarmManagerTabbedPage(AuthService authService, FarmerService farmerService, TelemetryHubService telemetryHub)
        : base(authService, farmerService, telemetryHub, "Quản lý vườn", showNotificationSettings: false)
    {
        var management = new ManagementService(farmerService);
        Title = "IGMS Quản Lý Vườn Sâm";
        BarBackgroundColor = Color.FromArgb("#1B5E20");
        BarTextColor = Colors.White;
        SelectedTabColor = Color.FromArgb("#C8E6C9");
        UnselectedTabColor = Color.FromArgb("#81C784");

        _gardens = new FarmGardensPage(management);
        _parcels = new FarmParcelsPage(management, FarmManagerApi.Resolve(authService));
        _devices = new FarmDevicesPage(management, FarmManagerApi.Resolve(authService), telemetryHub);
        _telemetry = new FarmTelemetryPage(management, telemetryHub);
        _irrigation = new FarmIrrigationPage(FarmManagerApi.Resolve(authService), telemetryHub);

        Children.Add(new ContentPage { Title = "Vườn Sâm", IconImageSource = CreateTabIcon("🌿"), Content = _gardens });
        Children.Add(new ContentPage { Title = "Lô Sâm", IconImageSource = CreateTabIcon("🌱"), Content = _parcels });
        Children.Add(new ContentPage { Title = "Thiết bị", IconImageSource = CreateTabIcon("📡"), Content = _devices });
        Children.Add(new ContentPage { Title = "Vi khí hậu", IconImageSource = CreateTabIcon("🌤️"), Content = _telemetry });
        Children.Add(new ContentPage { Title = "Tưới Sâm", IconImageSource = CreateTabIcon("💧"), Content = _irrigation });

        CurrentPageChanged += async (_, _) =>
        {
            await RefreshSelectedPageAsync();
            SyncTelemetryAutoRefresh();
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await RefreshSelectedPageAsync();
        SyncTelemetryAutoRefresh();
    }

    protected override void OnDisappearing()
    {
        _telemetry.StopAutoRefresh();
        base.OnDisappearing();
    }

    private void SyncTelemetryAutoRefresh()
    {
        if (CurrentPage is ContentPage { Content: FarmTelemetryPage })
            _telemetry.StartAutoRefresh();
        else
            _telemetry.StopAutoRefresh();
    }

    private Task RefreshSelectedPageAsync() => CurrentPage switch
    {
        ContentPage { Content: FarmGardensPage } => _gardens.RefreshDataAsync(),
        ContentPage { Content: FarmParcelsPage } => _parcels.RefreshDataAsync(),
        ContentPage { Content: FarmDevicesPage } => _devices.RefreshDataAsync(),
        ContentPage { Content: FarmTelemetryPage } => _telemetry.RefreshDataAsync(),
        ContentPage { Content: FarmIrrigationPage } => _irrigation.RefreshDataAsync(),
        _ => Task.CompletedTask
    };
}
