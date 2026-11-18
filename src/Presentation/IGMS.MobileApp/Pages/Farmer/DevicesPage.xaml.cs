using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public partial class DevicesPage : ContentPage
{
    private readonly FarmerService _farmerService;

    public DevicesPage(FarmerService farmerService)
    {
        InitializeComponent();
        _farmerService = farmerService;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    public async Task LoadAsync()
    {
        try
        {
            var dashboard = await _farmerService.GetDashboardAsync();
            DevicesList.ItemsSource = dashboard.Devices;
            var active = dashboard.Devices.Count(device =>
                string.Equals(device.Status, "Active", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(device.Status, "Online", StringComparison.OrdinalIgnoreCase));
            SummaryLabel.Text = $"{active}/{dashboard.Devices.Count} thiết bị đang hoạt động";
        }
        catch (Exception ex)
        {
            await (Application.Current?.MainPage ?? this).DisplayAlert("Thiết bị", ex.Message, "Đóng");
        }
        finally
        {
            PageRefresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object sender, EventArgs e) => await LoadAsync();

    private async void OnStartIrrigationClicked(object sender, EventArgs e)
    {
        var deviceId = (string)((Button)sender).CommandParameter;
        if (await (Application.Current?.MainPage ?? this).DisplayAlert("Xác nhận tưới", $"Gửi yêu cầu tưới 15 phút đến {deviceId}?", "Gửi yêu cầu", "Hủy"))
        {
            await SendAsync(deviceId, "ON", 900);
        }
    }

    private async void OnStopIrrigationClicked(object sender, EventArgs e)
    {
        var deviceId = (string)((Button)sender).CommandParameter;
        if (await (Application.Current?.MainPage ?? this).DisplayAlert("Xác nhận dừng tưới", $"Gửi yêu cầu dừng tưới đến {deviceId}?", "Gửi yêu cầu", "Hủy"))
        {
            await SendAsync(deviceId, "OFF", 1);
        }
    }

    private async Task SendAsync(string deviceId, string action, int seconds)
    {
        try
        {
            await _farmerService.SendIrrigationCommandAsync(new IrrigationRequest(deviceId, 1, action, seconds));
            await (Application.Current?.MainPage ?? this).DisplayAlert("Yêu cầu đã gửi", "Yêu cầu đã được ghi nhận. Hãy kiểm tra trạng thái thiết bị để xác nhận việc thực thi.", "Đóng");
        }
        catch (Exception ex)
        {
            await (Application.Current?.MainPage ?? this).DisplayAlert("Không thể gửi lệnh", ex.Message, "Đóng");
        }
    }
}
