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

    private async void OnRefreshing(object sender, EventArgs e) => await LoadTelemetryAsync();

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
            PumpLabel.Text = dashboard.LatestCommandAction switch
            {
                "ON" => "Yêu cầu bật tưới",
                "OFF" => "Yêu cầu tắt tưới",
                _ => "Chưa có lệnh"
            };
            PumpStatusLabel.Text = string.IsNullOrWhiteSpace(dashboard.LatestCommandStatus)
                ? "Chưa có trạng thái lệnh"
                : $"Trạng thái: {dashboard.LatestCommandStatus}";
            AlertsLabel.Text = dashboard.UnacknowledgedAlertCount == 0
                ? "Không có cảnh báo chưa xử lý"
                : $"{dashboard.UnacknowledgedAlertCount} cảnh báo chưa xử lý";
            var onlineDevices = dashboard.Devices.Count(device => string.Equals(device.Status, "Active", StringComparison.OrdinalIgnoreCase) || string.Equals(device.Status, "Online", StringComparison.OrdinalIgnoreCase));
            DevicesSummaryLabel.Text = $"{onlineDevices}/{dashboard.Devices.Count} thiết bị đang hoạt động";
            StatusLabel.Text = $"{dashboard.Location ?? "Chưa có vị trí"} · Cập nhật lúc {DateTime.Now:t}";
        }
        catch (HttpRequestException)
        {
            StatusLabel.Text = "Không thể kết nối IGMS API.";
        }
        catch (InvalidOperationException exception)
        {
            StatusLabel.Text = exception.Message;
        }
        finally
        {
            PageRefresh.IsRefreshing = false;
        }
    }
}
