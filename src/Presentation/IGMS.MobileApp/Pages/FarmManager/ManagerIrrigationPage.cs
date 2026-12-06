using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public sealed class ManagerIrrigationPage : ContentPage
{
    private readonly ManagementService _management;
    private readonly FarmerService _api;
    private readonly OptionSelector _gardenPicker = new() { Title = "Chọn vườn" };
    private readonly OptionSelector _devicePicker = new() { Title = "Chọn thiết bị" };
    private List<GardenSummary> _gardens = [];
    private List<ManagedDevice> _devices = [];

    public ManagerIrrigationPage(ManagementService management, FarmerService api)
    {
        _management = management; _api = api;
        var heading = new Label { Text = "Điều khiển tưới", FontSize = 28, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#2E7D32") };
        var duration = new Entry { Text = "900", Keyboard = Keyboard.Numeric, Placeholder = "Thời gian (giây)" };
        var relay = new Entry { Text = "1", Keyboard = Keyboard.Numeric, Placeholder = "Kênh relay" };
        var start = new Button { Text = "Bật tưới" }; var stop = new Button { Text = "Tắt tưới", BackgroundColor = Colors.Gray };
        start.Clicked += async (_, _) => await SendAsync("ON"); stop.Clicked += async (_, _) => await SendAsync("OFF");
        _gardenPicker.SelectedIndexChanged += (_, _) => RefreshDevices();
        Content = new ScrollView { Content = new VerticalStackLayout { Padding = 20, Spacing = 14, Children = { heading, _gardenPicker, _devicePicker, relay, duration, start, stop } } };
        async Task SendAsync(string action)
        {
            if (_gardenPicker.SelectedItem is not GardenSummary garden || _devicePicker.SelectedItem is not ManagedDevice device || !int.TryParse(relay.Text, out var relayId) || !int.TryParse(duration.Text, out var seconds)) { await DisplayAlert("Tưới", "Chọn vườn, thiết bị và nhập relay/thời gian hợp lệ.", "Đóng"); return; }
            try { await _api.SendForRoleAsync(HttpMethod.Post, "api/Irrigation/trigger", new { gardenId = garden.Id, deviceId = device.DeviceCode, relayId, action, durationSec = action == "ON" ? seconds : 1 }); await DisplayAlert("Tưới", "Lệnh đã được gửi.", "Đóng"); } catch (Exception ex) { await DisplayAlert("Không thể gửi lệnh", ex.Message, "Đóng"); }
        }
    }
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try { _gardens = await _management.GetGardensAsync(); _devices = await _management.GetDevicesAsync(); _gardenPicker.ItemsSource = _gardens; _gardenPicker.ItemDisplayBinding = new Binding("Name"); if (_gardens.Count > 0) _gardenPicker.SelectedIndex = 0; RefreshDevices(); }
        catch (Exception ex) { await DisplayAlert("Tưới", ex.Message, "Đóng"); }
    }
    private void RefreshDevices()
    {
        var gardenId = (_gardenPicker.SelectedItem as GardenSummary)?.Id;
        _devicePicker.ItemsSource = _devices.Where(d => gardenId is null || d.GardenId == gardenId).ToList(); _devicePicker.ItemDisplayBinding = new Binding("DeviceCode");
    }
}
