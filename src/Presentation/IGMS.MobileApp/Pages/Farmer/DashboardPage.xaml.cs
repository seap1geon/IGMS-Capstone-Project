using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public partial class DashboardPage : ContentPage
{
    private readonly FarmerService _farmerService;
    private bool _hasLoaded;

    public DashboardPage(FarmerService farmerService)
    {
        InitializeComponent();
        _farmerService = farmerService;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!_hasLoaded)
        {
            _hasLoaded = true;
            await LoadTelemetryAsync();
        }
    }

    private async void OnRefreshClicked(object sender, EventArgs e) => await LoadTelemetryAsync();

    private async Task LoadTelemetryAsync()
    {
        StatusLabel.Text = "Loading telemetry…";

        try
        {
            var dashboard = await _farmerService.GetDashboardAsync();
            GardenLabel.Text = string.IsNullOrWhiteSpace(dashboard.Location) ? dashboard.GardenName : $"{dashboard.GardenName} · {dashboard.Location}";
            SoilLabel.Text = dashboard.SoilMoisture is null ? "--" : $"{dashboard.SoilMoisture:F1}%";
            TemperatureLabel.Text = dashboard.AirTemperature is null ? "--" : $"{dashboard.AirTemperature:F1}°C";
            HumidityLabel.Text = dashboard.AirHumidity is null ? "--" : $"{dashboard.AirHumidity:F1}%";
            AlertsLabel.Text = dashboard.UnacknowledgedAlertCount.ToString();
            DevicesList.ItemsSource = dashboard.Devices;
            StatusLabel.Text = $"Cập nhật lúc {DateTime.Now:t}";
        }
        catch (HttpRequestException)
        {
            StatusLabel.Text = "Không thể kết nối IGMS API.";
        }
        catch (InvalidOperationException exception)
        {
            StatusLabel.Text = exception.Message;
        }
    }
}
