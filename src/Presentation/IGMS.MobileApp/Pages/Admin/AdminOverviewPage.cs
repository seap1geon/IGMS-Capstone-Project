using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public sealed class AdminOverviewPage : ContentPage
{
    private readonly ManagementService _management;
    private readonly Label _summary = new() { FontSize = 18, LineHeight = 1.7 };
    public AdminOverviewPage(ManagementService management)
    {
        _management = management;
        var heading = new Label { Text = "Tổng quan hệ thống", FontSize = 28, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#2E7D32") };
        var refresh = new Button { Text = "Làm mới" }; refresh.Clicked += async (_, _) => await LoadAsync();
        Content = new VerticalStackLayout { Padding = 20, Spacing = 16, Children = { heading, new Frame { Padding = 18, Content = _summary }, refresh } };
    }
    protected override async void OnAppearing() { base.OnAppearing(); await LoadAsync(); }
    private async Task LoadAsync()
    {
        try
        {
            _summary.Text = "Đang tải…";
            var gardens = await _management.GetGardensAsync(); var devices = await _management.GetDevicesAsync(); var readings = await _management.GetLatestTelemetryAsync();
            _summary.Text = $"{gardens.Count} vườn đang hoạt động\n{devices.Count} thiết bị đã đăng ký\n{devices.Count(d => string.Equals(d.Status, "Active", StringComparison.OrdinalIgnoreCase) || string.Equals(d.Status, "Online", StringComparison.OrdinalIgnoreCase))} thiết bị sẵn sàng\n{readings.Count} dữ liệu cảm biến mới nhất";
        }
        catch (Exception ex) { _summary.Text = ex.Message; }
    }
}
