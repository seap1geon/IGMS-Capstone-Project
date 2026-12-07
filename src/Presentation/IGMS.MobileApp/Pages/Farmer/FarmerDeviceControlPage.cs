using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public sealed class FarmerDeviceControlPage : FarmerSubPage
{
    private const int MinPumpDurationSeconds = 5;
    private const int MaxPumpDurationSeconds = 2700;
    private readonly FarmerService _farmerService;
    private readonly TelemetryHubService _telemetryHub;
    private readonly FarmerDevice _device;
    private readonly DeviceControlSummaryCard _summaryCard;
    private readonly bool _manualEnabled;
    private readonly Func<Task> _onUpdated;
    private readonly Label _selectionLabel;
    private readonly Label _feedbackLabel;
    private readonly Label _telemetryStatusLabel;
    private readonly Entry _customSeconds;
    private readonly Button _sendButton;
    private Button? _stopButton;
    private bool _canStartPump;
    private readonly Label _pumpGateNotice;
    private DeviceLightControlPanel? _lightControlPanel;
    private readonly VerticalStackLayout _pumpTab;
    private readonly VerticalStackLayout _lightTab;
    private int _selectedDurationSeconds = 600;
    private bool _isSending;
    private string? _pendingPumpAction;
    private DateTime _pendingPumpSinceUtc;
    private CancellationTokenSource? _telemetryRetryCts;
    private bool _isVisible;

    public FarmerDeviceControlPage(FarmerService farmerService, TelemetryHubService telemetryHub, FarmerDevice device, bool manualEnabled, Func<Task> onUpdated)
        : base($"Điều khiển · {device.DeviceCode}", "Máy bơm và đèn quang hợp", "📡")
    {
        _farmerService = farmerService;
        _telemetryHub = telemetryHub;
        _device = device;
        _summaryCard = new DeviceControlSummaryCard(BuildSummaryState());
        _manualEnabled = manualEnabled;
        _canStartPump = manualEnabled && device.IsOnline && string.Equals(device.SwitchMode, "AUTO", StringComparison.OrdinalIgnoreCase);
        _onUpdated = onUpdated;
        _selectionLabel = ManagerUi.Caption("Đã chọn thời lượng 10 phút");
        _feedbackLabel = ManagerUi.Caption("Chọn thời lượng rồi gửi lệnh.");
        _telemetryStatusLabel = ManagerUi.Caption("Đang kết nối dữ liệu thời gian thực...");
        _pumpGateNotice = ManagerUi.Caption("");
        _customSeconds = new Entry { Placeholder = $"Số giây tùy chỉnh ({MinPumpDurationSeconds}–{MaxPumpDurationSeconds})", Keyboard = Keyboard.Numeric, FontSize = 14, BackgroundColor = Colors.White };
        _sendButton = ManagerUi.PrimaryBtn("Bật máy bơm · 10 phút", StartPumpAsync);
        _stopButton = ManagerUi.SecondaryBtn("Tắt máy bơm", ConfirmStopAsync);

        PageBody.Children.Add(_summaryCard);
        PageBody.Children.Add(_telemetryStatusLabel);

        _pumpTab = new VerticalStackLayout { Spacing = 10 };
        _lightTab = new VerticalStackLayout { Spacing = 10 };
        _pumpTab.Children.Add(ManagerUi.SectionLabel("💦 CHỌN THỜI LƯỢNG TƯỚI"));
        var durations = new Grid { ColumnSpacing = 8, RowSpacing = 8 };
        for (var column = 0; column < 3; column++) durations.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        for (var row = 0; row < 2; row++) durations.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var durationPresets = new[] { 300, 600, 900, 1200, 1800, 2700 };
        for (var index = 0; index < durationPresets.Length; index++)
        {
            var seconds = durationPresets[index];
            var button = new Button
            {
                Text = ManagerUi.Duration(seconds),
                FontSize = 13,
                FontAttributes = FontAttributes.Bold,
                TextColor = ManagerUi.Primary,
                BackgroundColor = seconds == _selectedDurationSeconds ? Color.FromArgb("#C8E6C9") : ManagerUi.PrimarySoft,
                CornerRadius = 10,
                Padding = new Thickness(8, 12)
            };
            button.Clicked += (_, _) => SelectDuration(seconds);
            durations.Add(button, index % 3, index / 3);
        }
        var customButton = ManagerUi.SecondaryBtn("Chọn", ApplyCustomDurationAsync);
        var customDurationRow = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8,
            Children = { _customSeconds, customButton }
        };
        customDurationRow.SetColumn(customButton, 1);
        _pumpTab.Children.Add(ManagerUi.Card(new VerticalStackLayout
        {
            Spacing = 10,
            Children =
            {
                durations,
                customDurationRow,
                _selectionLabel
            }
        }));
        _pumpTab.Children.Add(ManagerUi.Card(_pumpGateNotice));
        var pumpActions = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 8,
            Children = { _sendButton, _stopButton }
        };
        pumpActions.SetColumn(_stopButton, 1);
        _pumpTab.Children.Add(pumpActions);
        _pumpTab.Children.Add(_feedbackLabel);

        _lightControlPanel = new DeviceLightControlPanel(
            device.DeviceCode,
            device.LightLux,
            device.LightStatus,
            device.SwitchMode,
            device.LightThresholdLow,
            device.LightThresholdHigh,
            device.IsAutoLightEnabled,
            device.IsOnline,
            manualEnabled,
            async (action, seconds) => await SendCommandAsync(action, seconds, relayId: 3),
            async (low, high, autoEnabled) =>
            {
                await _farmerService.UpdateLightThresholdAsync(device.DeviceCode, low, high, autoEnabled);
                device.LightThresholdLow = low;
                device.LightThresholdHigh = high;
                device.IsAutoLightEnabled = autoEnabled;
                return "Đã lưu và đồng bộ cấu hình ngưỡng ánh sáng xuống thiết bị.";
            });
        _lightTab.Children.Add(_lightControlPanel);

        var tabs = new SegmentedControl(["Máy bơm", "Đèn chiếu sáng"]);
        var tabContent = new Grid();
        tabContent.Children.Add(_pumpTab);
        tabContent.Children.Add(_lightTab);
        _lightTab.IsVisible = false;
        tabs.SelectionChanged += (_, index) =>
        {
            _pumpTab.IsVisible = index == 0;
            _lightTab.IsVisible = index == 1;
        };
        PageBody.Children.Add(tabs);
        PageBody.Children.Add(tabContent);
        UpdateControlAvailability();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _isVisible = true;
        _telemetryHub.ReadingReceived += OnTelemetryReceived;
        _telemetryRetryCts?.Cancel();
        _telemetryRetryCts?.Dispose();
        _telemetryRetryCts = new CancellationTokenSource();
        _ = MaintainTelemetryConnectionAsync(_telemetryRetryCts.Token);
        _summaryCard.Update(BuildSummaryState());
        UpdateControlAvailability();
    }

    protected override void OnDisappearing()
    {
        _isVisible = false;
        _telemetryHub.ReadingReceived -= OnTelemetryReceived;
        _telemetryRetryCts?.Cancel();
        _telemetryRetryCts?.Dispose();
        _telemetryRetryCts = null;
        base.OnDisappearing();
    }

    private async Task MaintainTelemetryConnectionAsync(CancellationToken cancellationToken)
    {
        while (_isVisible && !cancellationToken.IsCancellationRequested)
        {
            if (_telemetryHub.State == Microsoft.AspNetCore.SignalR.Client.HubConnectionState.Disconnected)
            {
                await MainThread.InvokeOnMainThreadAsync(() => _telemetryStatusLabel.Text = "Đang kết nối lại dữ liệu thời gian thực...");
                try
                {
                    await _telemetryHub.StartAsync(cancellationToken: cancellationToken);
                    if (_telemetryHub.IsConnected)
                        await MainThread.InvokeOnMainThreadAsync(() => _telemetryStatusLabel.Text = "Đã kết nối dữ liệu thời gian thực.");
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
                catch (Exception)
                {
                    await MainThread.InvokeOnMainThreadAsync(() => _telemetryStatusLabel.Text = "Chưa kết nối được. Đang thử lại sau 5 giây...");
                }
            }
            else if (_telemetryHub.IsConnected)
            {
                await MainThread.InvokeOnMainThreadAsync(() => _telemetryStatusLabel.Text = "Đã kết nối dữ liệu thời gian thực.");
            }

            try { await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
        }
    }

    private void OnTelemetryReceived(TelemetryReading reading)
    {
        if (!string.Equals(reading.DeviceId, _device.DeviceCode, StringComparison.OrdinalIgnoreCase)) return;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (!_isVisible) return;
            if (reading.SwitchMode is not null) _device.SwitchMode = reading.SwitchMode;
            if (reading.LightStatus is not null) _device.LightStatus = reading.LightStatus;
            if (reading.PumpStatus is not null) _device.IsIrrigating = string.Equals(reading.PumpStatus, "ON", StringComparison.OrdinalIgnoreCase);
            _device.SoilMoisture = reading.SoilMoisture;
            _device.AirTemperature = reading.AirTemp;
            _device.AirHumidity = reading.AirHumidity;
            _device.LightLux = reading.LightLux;
            _device.BatteryPct = reading.BatteryPct;
            _device.RssiDbm = reading.RssiDbm;
            _device.LastReadingAt = reading.Timestamp;
            _telemetryStatusLabel.Text = $"Trực tiếp · {reading.Timestamp.ToLocalTime():HH:mm:ss}";
            _summaryCard.Update(BuildSummaryState());
            _lightControlPanel?.UpdateDeviceState(_device.SwitchMode, _device.LightStatus, _device.LightLux, _device.IsOnline, reading.Timestamp);
            if (reading.PumpStatus is not null && _pendingPumpAction is not null &&
                TelemetryTimestamp.AsUtc(reading.Timestamp) >= _pendingPumpSinceUtc)
            {
                var reportedPumpStatus = reading.PumpStatus.ToUpperInvariant();
                if (reportedPumpStatus == _pendingPumpAction)
                {
                    _feedbackLabel.Text = _pendingPumpAction == "ON"
                        ? "Đã xác nhận: máy bơm đang bật."
                        : "Đã xác nhận: máy bơm đã tắt.";
                    _pendingPumpAction = null;
                }
                else if (DateTime.UtcNow - _pendingPumpSinceUtc >= TimeSpan.FromSeconds(30))
                {
                    _feedbackLabel.Text = $"Chưa nhận được xác nhận máy bơm {_pendingPumpAction} từ thiết bị.";
                    _pendingPumpAction = null;
                }
            }
            UpdateControlAvailability();
        });
    }

    private void UpdateControlAvailability()
    {
        _canStartPump = _manualEnabled && _device.IsOnline
            && string.Equals(_device.SwitchMode, "AUTO", StringComparison.OrdinalIgnoreCase);
        var pumpIsOn = _device.IsIrrigating;
        UpdatePumpStartButton(pumpIsOn);
        if (_stopButton is not null)
        {
            _stopButton.IsEnabled = pumpIsOn && !_isSending && _pendingPumpAction is null;
            _stopButton.Text = pumpIsOn ? "Tắt máy bơm" : "Máy bơm đang tắt";
        }
        _pumpGateNotice.Text = !_manualEnabled
            ? "Tưới thủ công đang bị khóa. Bật tùy chọn này trong trang Thiết bị để gửi lệnh."
            : !_device.IsOnline
                ? "Thiết bị đang ngoại tuyến. Lệnh bật bơm bị khóa."
                : !_canStartPump
                    ? $"Công tắc đang ở nấc {SwitchLabel(_device.SwitchMode)}. Chuyển sang TỰ ĐỘNG để bật bơm từ xa."
                    : "Thiết bị trực tuyến · công tắc TỰ ĐỘNG · có thể bật bơm từ xa.";
    }

    private static string SwitchLabel(string mode) => mode.ToUpperInvariant() switch
    {
        "OFF" => "TẮT",
        "MANUAL" => "THỦ CÔNG",
        _ => "TỰ ĐỘNG"
    };

    private void UpdatePumpStartButton(bool pumpIsOn)
    {
        _sendButton.Text = pumpIsOn ? "Máy bơm đang bật" : $"Bật máy bơm · {ManagerUi.Duration(_selectedDurationSeconds)}";
        _sendButton.BackgroundColor = pumpIsOn ? Color.FromArgb("#15803D") : ManagerUi.PrimaryButton;
        _sendButton.IsEnabled = _canStartPump && !pumpIsOn && !_isSending && _pendingPumpAction is null;
    }

    private DeviceControlSummaryState BuildSummaryState() => new(
        _device.DeviceCode,
        _device.DeviceType ?? "",
        string.IsNullOrWhiteSpace(_device.GardenName)
            ? _device.ParcelDisplayName
            : $"{_device.GardenName} · {_device.ParcelDisplayName}",
        _device.IsOnline,
        _device.SwitchMode,
        _device.IsIrrigating ? "ON" : "OFF",
        _device.LightStatus,
        _device.SoilMoisture,
        _device.AirTemperature,
        _device.AirHumidity,
        _device.LightLux,
        _device.BatteryPct,
        _device.RssiDbm,
        _device.LastReadingAt);

    private async Task ApplyCustomDurationAsync()
    {
        if (!int.TryParse(_customSeconds.Text, out var value) || value < MinPumpDurationSeconds || value > MaxPumpDurationSeconds)
        {
            await ManagerUi.AlertAsync("Thời gian không hợp lệ", $"Nhập từ {MinPumpDurationSeconds} đến {MaxPumpDurationSeconds} giây.");
            return;
        }

        SelectDuration(value);
    }

    private void SelectDuration(int seconds)
    {
        _selectedDurationSeconds = seconds;
        _customSeconds.Text = string.Empty;
        _selectionLabel.Text = $"Đã chọn thời lượng {ManagerUi.Duration(seconds)}";
        UpdatePumpStartButton(_device.IsIrrigating);
        _feedbackLabel.Text = "Kiểm tra thời lượng rồi nhấn nút gửi để xác nhận.";
    }

    private async Task StartPumpAsync()
    {
        if (!_canStartPump || _device.IsIrrigating) return;
        await SendCommandAsync("ON", _selectedDurationSeconds);
    }

    private async Task ConfirmStopAsync()
    {
        if (!_device.IsIrrigating || _isSending) return;
        var confirmed = await WorkspaceDialogs.DisplayAlertAsync(
            "Dừng tưới",
            "Gửi yêu cầu tắt máy bơm cho thiết bị này?",
            "Tắt máy bơm",
            "Hủy");
        if (confirmed) await SendCommandAsync("OFF", 1);
    }

    private async Task SendCommandAsync(string action, int seconds, int relayId = 1)
    {
        if (action == "ON" && relayId == 1 && !_canStartPump) return;
        if (action == "OFF" && relayId == 1 && !_device.IsIrrigating) return;
        if (action == "ON" && relayId == 3 &&
            (!_device.IsOnline || !string.Equals(_device.SwitchMode, "AUTO", StringComparison.OrdinalIgnoreCase))) return;
        if (_isSending) return;
        _isSending = true;
        if (relayId == 1)
        {
            _pendingPumpAction = action;
            _pendingPumpSinceUtc = DateTime.UtcNow;
            _feedbackLabel.Text = action == "ON"
                ? $"Đã gửi yêu cầu tưới {ManagerUi.Duration(seconds)}. Đang chờ thiết bị xác nhận."
                : "Đã gửi yêu cầu tắt bơm. Đang chờ thiết bị xác nhận.";
        }
        _sendButton.IsEnabled = false;
        var relayLabel = relayId == 3 ? "đèn" : "tưới";
        try
        {
            await WorkspaceDialogs.RunWithLoadingAsync(
                action == "ON" ? $"Đang bật {relayLabel}…" : $"Đang tắt {relayLabel}…",
                async () =>
                {
                    await _farmerService.SendIrrigationCommandAsync(new IrrigationRequest(_device.DeviceCode, relayId, action, seconds));
                    await _onUpdated();
                });
            if (relayId == 1 && _pendingPumpAction is not null)
                _feedbackLabel.Text = action == "ON"
                    ? $"Đã gửi yêu cầu tưới {ManagerUi.Duration(seconds)}. Đang chờ thiết bị xác nhận."
                    : "Đã gửi yêu cầu tắt bơm. Đang chờ thiết bị xác nhận.";
        }
        catch (Exception ex)
        {
            if (relayId == 1) _pendingPumpAction = null;
            if (relayId == 3) throw;
            _feedbackLabel.Text = $"Không thể gửi lệnh {relayLabel}: {ex.Message}";
        }
        finally
        {
            _isSending = false;
            UpdateControlAvailability();
        }
    }

    private static string FormatMetric(double? value, string unit) => value is null ? "--" : $"{value:0.0}{unit}";
    private static string AssessSoil(double? value) => value is null ? "Chưa có dữ liệu" : value < 50 ? "Rất khô" : value < 65 ? "Hơi khô" : value <= 85 ? "Lý tưởng" : "Quá ẩm";
    private static string AssessTemperature(double? value) => value is null ? "Chưa có dữ liệu" : value < 15 ? "Lạnh" : value <= 28 ? "Lý tưởng" : value <= 32 ? "Hơi cao" : "Rất nóng";
}
