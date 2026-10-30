using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public partial class DevicesPage : ContentPage
{
    private readonly FarmerService _farmerService;
    public DevicesPage(FarmerService farmerService) { InitializeComponent(); _farmerService = farmerService; }
    protected override async void OnAppearing() { base.OnAppearing(); await LoadAsync(); }
    private async Task LoadAsync()
    {
        try { DevicesList.ItemsSource = (await _farmerService.GetDashboardAsync()).Devices; }
        catch (Exception ex) { await DisplayAlert("Thiết bị", ex.Message, "Đóng"); }
    }
    private async void OnRefreshClicked(object sender, EventArgs e) => await LoadAsync();
    private async void OnStartIrrigationClicked(object sender, EventArgs e) => await SendAsync((string)((Button)sender).CommandParameter, "ON", 900);
    private async void OnStopIrrigationClicked(object sender, EventArgs e) => await SendAsync((string)((Button)sender).CommandParameter, "OFF", 1);
    private async Task SendAsync(string deviceId, string action, int seconds)
    {
        try { await _farmerService.SendIrrigationCommandAsync(new IrrigationRequest(deviceId, 1, action, seconds)); await DisplayAlert("Tưới", "Lệnh đã được gửi đến thiết bị.", "Đóng"); }
        catch (Exception ex) { await DisplayAlert("Không thể gửi lệnh", ex.Message, "Đóng"); }
    }
}
