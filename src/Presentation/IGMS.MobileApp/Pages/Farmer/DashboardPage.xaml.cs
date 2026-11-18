using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public partial class DashboardPage : WorkspaceTabView
{
    private static readonly TimeSpan AutoRefreshInterval = TimeSpan.FromSeconds(5);
    private readonly FarmerService _farmerService;
    private readonly SemaphoreSlim _loadLock = new(1, 1);
    private bool _hasLoaded;
    private CancellationTokenSource? _autoRefreshCts;

    public DashboardPage(FarmerService farmerService)
    {
        InitializeComponent();
        _farmerService = farmerService;
    }

    public override async Task OnTabSelectedAsync()
    {
        if (!_hasLoaded)
        {
            _hasLoaded = true;
            await LoadTelemetryAsync();
        }

        StartAutoRefresh();
    }

    public override void OnTabDeselected() => StopAutoRefresh();

    private async void OnRefreshing(object sender, EventArgs e) => await LoadTelemetryAsync();

    private void StartAutoRefresh()
    {
        if (_autoRefreshCts is not null)
            return;

        _autoRefreshCts = new CancellationTokenSource();
        _ = AutoRefreshAsync(_autoRefreshCts.Token);
    }

    private void StopAutoRefresh()
    {
        _autoRefreshCts?.Cancel();
        _autoRefreshCts?.Dispose();
        _autoRefreshCts = null;
    }

    private async Task AutoRefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                await Task.Delay(AutoRefreshInterval, cancellationToken);
                await MainThread.InvokeOnMainThreadAsync(() => LoadTelemetryAsync(showRefreshIndicator: false));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The dashboard is no longer visible.
        }
    }

    private async Task LoadTelemetryAsync(bool showRefreshIndicator = true)
    {
        if (!await _loadLock.WaitAsync(0))
            return;

        if (showRefreshIndicator)
        {
            PageRefresh.IsRefreshing = true;
            StatusLabel.Text = "Loading telemetry…";
        }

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
            if (showRefreshIndicator)
                PageRefresh.IsRefreshing = false;
            _loadLock.Release();
        }
    }
}
