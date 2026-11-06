using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public class FarmManagerTabbedPage : RoleTabbedPage
{
    private readonly FarmGardensPage _gardens;
    private readonly FarmParcelsPage _parcels;
    private readonly FarmDevicesPage _devices;
    private readonly FarmTelemetryPage _telemetry;
    private readonly FarmIrrigationPage _irrigation;

    public FarmManagerTabbedPage(AuthService authService, FarmerService farmerService)
        : base(authService, farmerService)
    {
        var management = new ManagementService(farmerService);

        _gardens = new FarmGardensPage(management);
        _parcels = new FarmParcelsPage(management);
        _devices = new FarmDevicesPage(management);
        _telemetry = new FarmTelemetryPage(management);
        _irrigation = new FarmIrrigationPage(management);

        Children.Add(new ContentPage { Title = "Vườn", Content = _gardens });
        Children.Add(new ContentPage { Title = "Lô", Content = _parcels });
        Children.Add(new ContentPage { Title = "Thiết bị", Content = _devices });
        Children.Add(new ContentPage { Title = "Vi khí hậu", Content = _telemetry });
        Children.Add(new ContentPage { Title = "Tưới", Content = _irrigation });

        CurrentPageChanged += async (_, _) => await RefreshSelectedPageAsync();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await RefreshSelectedPageAsync();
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
