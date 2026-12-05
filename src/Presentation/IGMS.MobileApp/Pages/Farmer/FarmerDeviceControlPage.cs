using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public sealed class FarmerDeviceControlPage : FarmerSubPage
{
    private readonly FarmerService _farmerService;
    private readonly FarmerDevice _device;
    private readonly bool _manualEnabled;
    private readonly Func<Task> _onUpdated;
    private readonly Label _selectionLabel;
    private readonly Label _feedbackLabel;
    private readonly Entry _customMinutes;
    private readonly Button _sendButton;
    private readonly VerticalStackLayout _stopConfirmation;
    private int _selectedDurationSeconds = 600;
    private bool _isSending;

    public FarmerDeviceControlPage(FarmerService farmerService, FarmerDevice device, bool manualEnabled, Func<Task> onUpdated)
        : base($"Điều khiển · {device.DeviceCode}", "Theo dõi cảm biến và thao tác tưới", "📡")
    {
        _farmerService = farmerService;
        _device = device;
        _manualEnabled = manualEnabled;
        _onUpdated = onUpdated;
        _selectionLabel = FarmerUi.Label("Đã chọn thời lượng 10 phút", 13, FarmerUi.GreenDark, FontAttributes.Bold);
        _feedbackLabel = FarmerUi.Label("Lệnh tưới chỉ được gửi sau khi bạn nhấn xác nhận bên dưới.", 12, FarmerUi.Muted);
        _customMinutes = new Entry { Placeholder = "Số phút (1–45)", Keyboard = Keyboard.Numeric, FontSize = 14, BackgroundColor = Colors.White };
        _sendButton = new Button
        {
            Text = "Gửi lệnh tưới 10 phút",
            FontSize = 14,
            FontAttributes = FontAttributes.Bold,
            TextColor = Colors.White,
            BackgroundColor = FarmerUi.Green,
            CornerRadius = 12,
            Padding = new Thickness(14, 12)
        };
        _sendButton.Clicked += OnSendIrrigationClicked;

        PageBody.Children.Add(FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                FarmerUi.Label($"📡 {device.DeviceCode}", 18, FarmerUi.GreenDark, FontAttributes.Bold),
                FarmerUi.Label($"{device.ParcelDisplayName} · {device.DeviceStatusText}", 12, FarmerUi.Muted),
                new BoxView { HeightRequest = 1, BackgroundColor = Color.FromArgb("#E0ECE0" ) },
                FarmerUi.Label($"💧 Độ ẩm đất: {FormatMetric(device.SoilMoisture, "%")} · {AssessSoil(device.SoilMoisture)}", 13, FarmerUi.Text),
                FarmerUi.Label($"🌡️ Nhiệt độ: {FormatMetric(device.AirTemperature, "°C")} · {AssessTemperature(device.AirTemperature)}", 13, FarmerUi.Text),
                FarmerUi.Label($"💧 Độ ẩm không khí: {FormatMetric(device.AirHumidity, "%")}", 13, FarmerUi.Text),
                FarmerUi.Label($"☀️ Ánh sáng: {(device.LightLux is null ? "--" : $"{device.LightLux:N0} lx")}", 13, FarmerUi.Text),
                FarmerUi.Label($"🔋 Pin: {(device.BatteryPct is null ? "--" : $"{device.BatteryPct}%")} · 📶 Tín hiệu: {(device.RssiDbm is null ? "--" : $"{device.RssiDbm} dBm")}", 12, FarmerUi.Muted),
                FarmerUi.Label($"⟳ Cập nhật: {device.LastReadingAt?.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss") ?? "Chưa có số đo"}", 11, FarmerUi.Muted)
            }
        }, padding: 14));

        PageBody.Children.Add(FarmerUi.Label("💦 CHỌN THỜI LƯỢNG TƯỚI", 12, FarmerUi.Muted, FontAttributes.Bold));
        var durations = new Grid { ColumnSpacing = 8, RowSpacing = 8 };
        for (var column = 0; column < 3; column++) durations.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        for (var row = 0; row < 2; row++) durations.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var minutes = new[] { 5, 10, 15, 20, 30, 45 };
        for (var index = 0; index < minutes.Length; index++)
        {
            var value = minutes[index];
            var button = new Button
            {
                Text = $"{value} phút",
                FontSize = 13,
                FontAttributes = FontAttributes.Bold,
                TextColor = FarmerUi.GreenDark,
                BackgroundColor = value == 10 ? Color.FromArgb("#C8E6C9") : FarmerUi.GreenSoft,
                CornerRadius = 10,
                Padding = new Thickness(8, 12)
            };
            button.Clicked += (_, _) => SelectDuration(value);
            durations.Add(button, index % 3, index / 3);
        }
        var customButton = CustomDurationButton();
        var customDurationRow = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8,
            Children = { _customMinutes, customButton }
        };
        customDurationRow.SetColumn(customButton, 1);
        PageBody.Children.Add(FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 10,
            Children =
            {
                durations,
                customDurationRow,
                _selectionLabel
            }
        }, padding: 12));
        PageBody.Children.Add(_feedbackLabel);
        if (!manualEnabled)
            PageBody.Children.Add(FarmerUi.Card(FarmerUi.Label("Tưới thủ công đang bị khóa. Bật tùy chọn này trong trang Thiết bị để gửi lệnh.", 12, Color.FromArgb("#7A271A")), Color.FromArgb("#F6C5BF"), 12));
        _sendButton.IsEnabled = manualEnabled;
        PageBody.Children.Add(_sendButton);

        var stopButton = new Button
        {
            Text = "Dừng tưới",
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#B3261E"),
            BackgroundColor = Color.FromArgb("#FCE9E7"),
            CornerRadius = 12,
            Padding = new Thickness(14, 11),
            IsVisible = device.IsIrrigating
        };
        stopButton.Clicked += (_, _) => _stopConfirmation.IsVisible = true;
        _stopConfirmation = new VerticalStackLayout
        {
            IsVisible = false,
            Spacing = 8,
            Children =
            {
                FarmerUi.Label("Gửi yêu cầu dừng tưới đến thiết bị?", 13, FarmerUi.Text, FontAttributes.Bold),
                new HorizontalStackLayout
                {
                    Spacing = 8,
                    Children =
                    {
                        ConfirmationButton("Xác nhận dừng", Color.FromArgb("#B3261E"), Colors.White, async () => await SendCommandAsync("OFF", 1)),
                        ConfirmationButton("Hủy", Color.FromArgb("#F2F4F7"), FarmerUi.Text, () => { _stopConfirmation.IsVisible = false; return Task.CompletedTask; })
                    }
                }
            }
        };
        if (device.IsIrrigating)
            PageBody.Children.Add(FarmerUi.Card(new VerticalStackLayout { Spacing = 8, Children = { stopButton, _stopConfirmation } }, Color.FromArgb("#F6C5BF"), 12));
    }

    private Button CustomDurationButton()
    {
        var button = new Button { Text = "Chọn", FontSize = 12, TextColor = FarmerUi.GreenDark, BackgroundColor = FarmerUi.GreenSoft, CornerRadius = 10, Padding = new Thickness(12, 8) };
        button.Clicked += (_, _) =>
        {
            if (int.TryParse(_customMinutes.Text, out var value) && value is >= 1 and <= 45) SelectDuration(value);
            else _feedbackLabel.Text = "Nhập thời lượng hợp lệ từ 1 đến 45 phút.";
        };
        return button;
    }

    private void SelectDuration(int minutes)
    {
        _selectedDurationSeconds = minutes * 60;
        _selectionLabel.Text = $"Đã chọn thời lượng {minutes} phút";
        _sendButton.Text = $"Gửi lệnh tưới {minutes} phút";
        _feedbackLabel.Text = "Kiểm tra thời lượng rồi nhấn nút gửi để xác nhận.";
    }

    private async void OnSendIrrigationClicked(object? sender, EventArgs e)
    {
        if (!_manualEnabled) return;
        await SendCommandAsync("ON", _selectedDurationSeconds);
    }

    private async Task SendCommandAsync(string action, int seconds)
    {
        if (_isSending) return;
        _isSending = true;
        _sendButton.IsEnabled = false;
        try
        {
            await WorkspaceDialogs.RunWithLoadingAsync(
                action == "ON" ? "Đang gửi lệnh tưới…" : "Đang gửi lệnh dừng…",
                async () =>
                {
                    await _farmerService.SendIrrigationCommandAsync(new IrrigationRequest(_device.DeviceCode, 1, action, seconds));
                    _device.IsIrrigating = action == "ON";
                    _device.RemainingDurationSec = action == "ON" ? seconds : 0;
                    await _onUpdated();
                });
            _feedbackLabel.Text = action == "ON"
                ? $"Đã gửi yêu cầu tưới {seconds / 60} phút. Theo dõi trạng thái thiết bị để xác nhận thực thi."
                : "Đã gửi yêu cầu dừng tưới. Theo dõi trạng thái thiết bị để xác nhận thực thi.";
            _stopConfirmation.IsVisible = false;
        }
        catch (Exception ex)
        {
            _feedbackLabel.Text = $"Không thể gửi lệnh: {ex.Message}";
        }
        finally
        {
            _isSending = false;
            _sendButton.IsEnabled = _manualEnabled;
        }
    }

    private Button ConfirmationButton(string text, Color background, Color foreground, Func<Task> action)
    {
        var button = new Button { Text = text, FontSize = 12, FontAttributes = FontAttributes.Bold, BackgroundColor = background, TextColor = foreground, CornerRadius = 10, Padding = new Thickness(12, 9) };
        button.Clicked += async (_, _) => await action();
        return button;
    }

    private static string FormatMetric(double? value, string unit) => value is null ? "--" : $"{value:0.0}{unit}";
    private static string AssessSoil(double? value) => value is null ? "Chưa có dữ liệu" : value < 50 ? "Rất khô" : value < 65 ? "Hơi khô" : value <= 85 ? "Lý tưởng" : "Quá ẩm";
    private static string AssessTemperature(double? value) => value is null ? "Chưa có dữ liệu" : value < 15 ? "Lạnh" : value <= 28 ? "Lý tưởng" : value <= 32 ? "Hơi cao" : "Rất nóng";
}
