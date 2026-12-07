using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

/// <summary>Separate pump and lighting controls for one Farm Manager device.</summary>
public sealed class FarmManagerDeviceControlPage : ManagerSubPage
{
    private const int MinPumpDurationSeconds = 5;
    private const int MaxPumpDurationSeconds = 2700;
    private readonly FarmManagerApi _api;
    private readonly TelemetryHubService _telemetryHub;
    private readonly IrrigationDeviceItem _device;
    private TelemetryReading? _reading;
    private readonly DeviceControlSummaryCard _summaryCard;
    private readonly Label _telemetryStatus = ManagerUi.Caption("Đang kết nối dữ liệu thời gian thực...");
    private bool _isOnline;
    private readonly bool _serverAllowsStart;
    private bool _canStart;
    private readonly int _maxDurationSeconds;
    private readonly Entry _customSeconds;
    private readonly Label _durationSelection = ManagerUi.Caption("");
    private readonly Label _pumpStatus = ManagerUi.Caption("Chọn thời lượng rồi gửi lệnh.");
    private readonly Label _pumpGate = ManagerUi.Caption("");
    private Button? _startPumpButton;
    private Button? _stopPumpButton;
    private DeviceLightControlPanel? _lightPanel;
    private List<int> _durationPresets = [];
    private int _selectedDurationSeconds = 600;
    private string? _pendingPumpAction;
    private DateTime _pendingPumpSinceUtc;
    private bool _isSending;
    private bool _isVisible;
    private CancellationTokenSource? _telemetryRetryCts;
    private readonly SegmentedControl _tabs = new(["Máy bơm", "Đèn chiếu sáng"]);
    private readonly VerticalStackLayout _pumpTab = new() { Spacing = 10 };
    private readonly VerticalStackLayout _lightTab = new() { Spacing = 10, IsVisible = false };

    public FarmManagerDeviceControlPage(
        FarmManagerApi api,
        TelemetryHubService telemetryHub,
        IrrigationDeviceItem device,
        TelemetryReading? reading,
        bool isOnline,
        bool serverAllowsStart,
        int maxDurationSeconds)
        : base($"Điều khiển · {device.DeviceCode}", "Máy bơm và đèn quang hợp")
    {
        _api = api;
        _telemetryHub = telemetryHub;
        _device = device;
        _reading = reading;
        _isOnline = isOnline;
        _serverAllowsStart = serverAllowsStart;
        _maxDurationSeconds = Math.Clamp(maxDurationSeconds, MinPumpDurationSeconds, MaxPumpDurationSeconds);
        _customSeconds = new Entry
        {
            Placeholder = $"Số giây tùy chỉnh ({MinPumpDurationSeconds}–{_maxDurationSeconds})",
            Keyboard = Keyboard.Numeric,
            FontSize = 14,
            BackgroundColor = Colors.White
        };
        _durationPresets = new[] { 300, 600, 900, 1200, 1800, 2700 }
            .Where(seconds => seconds <= _maxDurationSeconds).ToList();
        if (_durationPresets.Count == 0) _durationPresets.Add(_maxDurationSeconds);
        _selectedDurationSeconds = _durationPresets.Contains(600) ? 600 : _durationPresets[0];
        _summaryCard = new DeviceControlSummaryCard(BuildSummaryState());
        UpdateControlAvailability();

        Body.Children.Add(_summaryCard);
        Body.Children.Add(_telemetryStatus);

        BuildPumpTab();
        _tabs.SelectionChanged += (_, index) =>
        {
            _pumpTab.IsVisible = index == 0;
            _lightTab.IsVisible = index == 1;
        };
        Body.Children.Add(_tabs);
        var tabContent = new Grid();
        tabContent.Children.Add(_pumpTab);
        tabContent.Children.Add(_lightTab);
        Body.Children.Add(tabContent);

        _lightPanel = new DeviceLightControlPanel(
            device.DeviceCode,
            reading?.LightLux,
            device.LightStatus,
            device.SwitchMode,
            device.LightThresholdLow,
            device.LightThresholdHigh,
            device.IsAutoLightEnabled,
            isOnline,
            serverAllowsStart,
            async (action, seconds) => await SendRelayAsync(3, action, seconds),
            async (low, high, autoEnabled) =>
            {
                var result = await _api.UpdateLightThresholdAsync(device.GardenId, device.DeviceCode, low, high, autoEnabled);
                device.LightThresholdLow = low;
                device.LightThresholdHigh = high;
                device.IsAutoLightEnabled = autoEnabled;
                return result.Message;
            }, _maxDurationSeconds);
        _lightTab.Children.Add(_lightPanel);
        UpdateControlAvailability();
    }

    private void BuildPumpTab()
    {
        _pumpTab.Children.Add(ManagerUi.SectionLabel("💦 CHỌN THỜI LƯỢNG TƯỚI"));
        var durations = new Grid { ColumnSpacing = 8, RowSpacing = 8 };
        for (var column = 0; column < 3; column++) durations.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        for (var row = 0; row < Math.Ceiling(_durationPresets.Count / 3d); row++) durations.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (var index = 0; index < _durationPresets.Count; index++)
        {
            var seconds = _durationPresets[index];
            var button = new Button
            {
                Text = ManagerUi.Duration(seconds),
                FontSize = 13,
                FontAttributes = FontAttributes.Bold,
                TextColor = ManagerUi.Primary,
                BackgroundColor = seconds == _selectedDurationSeconds ? Color.FromArgb("#C8E6C9") : Color.FromArgb("#E8F5E9"),
                CornerRadius = 10,
                Padding = new Thickness(8, 12)
            };
            button.Clicked += (_, _) => SelectDuration(seconds);
            durations.Add(button, index % 3, index / 3);
        }
        var customButton = ManagerUi.SecondaryBtn("Chọn", SelectCustomDurationAsync);
        var customRow = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8,
            Children = { _customSeconds, customButton }
        };
        customRow.SetColumn(customButton, 1);
        _pumpTab.Children.Add(ManagerUi.Card(new VerticalStackLayout
        {
            Spacing = 10,
            Children = { durations, customRow, _durationSelection }
        }));
        _pumpTab.Children.Add(ManagerUi.Card(_pumpGate));

        var buttons = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 8
        };
        _startPumpButton = ManagerUi.PrimaryBtn("Bật máy bơm", StartPumpAsync);
        buttons.Add(_startPumpButton, 0, 0);
        _stopPumpButton = ManagerUi.SecondaryBtn("Tắt máy bơm", () => SendPumpAsync("OFF", 1, false));
        buttons.Add(_stopPumpButton, 1, 0);
        _pumpTab.Children.Add(buttons);
        _pumpTab.Children.Add(_pumpStatus);
        UpdateDurationSelection();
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
    }

    protected override void OnDisappearing()
    {
        _isVisible = false;
        _telemetryHub.ReadingReceived -= OnTelemetryReceived;
        _telemetryRetryCts?.Cancel();
        _telemetryRetryCts?.Dispose();
        _telemetryRetryCts = null;
        _ = StopTelemetryAsync();
        base.OnDisappearing();
    }

    private async Task MaintainTelemetryConnectionAsync(CancellationToken cancellationToken)
    {
        while (_isVisible && !cancellationToken.IsCancellationRequested)
        {
            if (_telemetryHub.State == Microsoft.AspNetCore.SignalR.Client.HubConnectionState.Disconnected)
            {
                await MainThread.InvokeOnMainThreadAsync(() => _telemetryStatus.Text = "Đang kết nối lại dữ liệu thời gian thực...");
                try
                {
                    await _telemetryHub.StartAsync([_device.GardenId], cancellationToken);
                    if (_telemetryHub.IsConnected)
                        await MainThread.InvokeOnMainThreadAsync(() => _telemetryStatus.Text = "Đã kết nối dữ liệu thời gian thực.");
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
                catch (Exception)
                {
                    await MainThread.InvokeOnMainThreadAsync(() => _telemetryStatus.Text = "Chưa kết nối được. Đang thử lại sau 5 giây...");
                }
            }
            else if (_telemetryHub.IsConnected)
            {
                await MainThread.InvokeOnMainThreadAsync(() => _telemetryStatus.Text = "Đã kết nối dữ liệu thời gian thực.");
            }

            try { await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
        }
    }

    private void OnTelemetryReceived(TelemetryReading reading)
    {
        if (reading.GardenId != _device.GardenId ||
            !string.Equals(reading.DeviceId, _device.DeviceCode, StringComparison.OrdinalIgnoreCase)) return;

        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (!_isVisible) return;
            if (reading.SwitchMode is not null) _device.SwitchMode = reading.SwitchMode;
            if (reading.LightStatus is not null) _device.LightStatus = reading.LightStatus;
            if (reading.PumpStatus is not null) _device.PumpStatus = reading.PumpStatus;
            _reading = reading;
            _telemetryStatus.Text = $"Trực tiếp · {reading.Timestamp.ToLocalTime():HH:mm:ss}";
            _isOnline = TelemetryTimestamp.AsUtc(reading.Timestamp) >= DateTime.UtcNow.AddMinutes(-15);
            _summaryCard.Update(BuildSummaryState());
            UpdateControlAvailability();
            _lightPanel?.UpdateDeviceState(_device.SwitchMode, _device.LightStatus, reading.LightLux, _isOnline, reading.Timestamp);
            if (reading.PumpStatus is not null && _pendingPumpAction is not null &&
                TelemetryTimestamp.AsUtc(reading.Timestamp) >= _pendingPumpSinceUtc)
            {
                var reportedPumpStatus = reading.PumpStatus.ToUpperInvariant();
                if (reportedPumpStatus == _pendingPumpAction)
                {
                    _pumpStatus.Text = _pendingPumpAction == "ON"
                        ? "Đã xác nhận: máy bơm đang bật."
                        : "Đã xác nhận: máy bơm đã tắt.";
                    _pendingPumpAction = null;
                }
                else if (DateTime.UtcNow - _pendingPumpSinceUtc >= TimeSpan.FromSeconds(30))
                {
                    _pumpStatus.Text = $"Chưa nhận được xác nhận máy bơm {_pendingPumpAction} từ thiết bị.";
                    _pendingPumpAction = null;
                }
                UpdateControlAvailability();
            }
        });
    }

    private void UpdateControlAvailability()
    {
        _canStart = _serverAllowsStart && _isOnline &&
            string.Equals(_device.SwitchMode, "AUTO", StringComparison.OrdinalIgnoreCase);
        _pumpGate.Text = !_isOnline
            ? "Thiết bị đang ngoại tuyến. Lệnh bật bơm bị khóa."
            : !string.Equals(_device.SwitchMode, "AUTO", StringComparison.OrdinalIgnoreCase)
                ? $"Công tắc vật lý đang ở chế độ {SwitchLabel(_device.SwitchMode)}. Chuyển sang TỰ ĐỘNG để bật bơm từ xa."
                : !_serverAllowsStart
                    ? "Máy chủ đang khóa lệnh bật tưới tay. Bạn vẫn có thể gửi lệnh tắt."
                    : "Chọn thời lượng để gửi lệnh bật bơm. Công tắc vật lý đang ở chế độ TỰ ĐỘNG.";
        if (_stopPumpButton is not null)
        {
            var pumpIsOn = PumpIsOn;
            _stopPumpButton.IsEnabled = pumpIsOn && !_isSending && _pendingPumpAction is null;
            _stopPumpButton.Text = pumpIsOn ? "Tắt máy bơm" : "Máy bơm đang tắt";
        }
        UpdatePumpStartButton();
    }

    private DeviceControlSummaryState BuildSummaryState() => new(
        _device.DeviceCode,
        _device.DeviceType ?? "",
        _device.LocationText,
        _isOnline,
        _device.SwitchMode,
        _device.PumpStatus,
        _device.LightStatus,
        _reading?.SoilMoisture,
        _reading?.AirTemp,
        _reading?.AirHumidity,
        _reading?.LightLux,
        _reading?.BatteryPct,
        _reading?.RssiDbm,
        _reading?.Timestamp);

    private async Task StopTelemetryAsync()
    {
        try { await _telemetryHub.StopAsync(); }
        catch { /* A future visit will reconnect. */ }
    }

    private async Task StartPumpAsync()
    {
        if (!_canStart || PumpIsOn) return;
        await SendPumpAsync("ON", _selectedDurationSeconds, false);
    }

    private void SelectDuration(int seconds)
    {
        _selectedDurationSeconds = seconds;
        _customSeconds.Text = string.Empty;
        UpdateDurationSelection();
    }

    private async Task SelectCustomDurationAsync()
    {
        if (!int.TryParse(_customSeconds.Text, out var seconds) || seconds < MinPumpDurationSeconds || seconds > _maxDurationSeconds)
        {
            await ManagerUi.AlertAsync("Thời gian không hợp lệ", $"Nhập từ {MinPumpDurationSeconds} đến {_maxDurationSeconds} giây.");
            return;
        }
        _selectedDurationSeconds = seconds;
        _customSeconds.Text = string.Empty;
        UpdateDurationSelection();
    }

    private void UpdateDurationSelection()
    {
        _durationSelection.Text = $"Đã chọn thời lượng {ManagerUi.Duration(_selectedDurationSeconds)}";
        UpdatePumpStartButton();
    }

    private bool PumpIsOn => string.Equals(_device.PumpStatus, "ON", StringComparison.OrdinalIgnoreCase);

    private void UpdatePumpStartButton()
    {
        if (_startPumpButton is null) return;
        _startPumpButton.Text = PumpIsOn ? "Máy bơm đang bật" : $"Bật máy bơm · {ManagerUi.Duration(_selectedDurationSeconds)}";
        _startPumpButton.BackgroundColor = PumpIsOn ? Color.FromArgb("#15803D") : ManagerUi.PrimaryButton;
        _startPumpButton.IsEnabled = _canStart && !PumpIsOn && !_isSending && _pendingPumpAction is null;
    }

    private async Task SendPumpAsync(string action, int seconds, bool confirmHold)
    {
        if (action == "ON" && !_canStart) return;
        if (action == "OFF" && !string.Equals(_device.PumpStatus, "ON", StringComparison.OrdinalIgnoreCase)) return;
        if (_isSending) return;

        _isSending = true;
        _pendingPumpAction = action;
        _pendingPumpSinceUtc = DateTime.UtcNow;
        _pumpStatus.Text = PumpWaitingText(action);
        UpdateControlAvailability();
        var retryAfterHold = false;
        try
        {
            await _api.SendManualIrrigationAsync(_device.GardenId, _device.DeviceCode, action, seconds, confirmHold);
            if (_pendingPumpAction is not null) _pumpStatus.Text = PumpWaitingText(action);
        }
        catch (ApiException exception) when (exception.RequiresHoldConfirmation && !confirmHold)
        {
            _pendingPumpAction = null;
            retryAfterHold = await ManagerUi.ConfirmAsync("Lô đang tạm dừng tưới", exception.Message, "Vẫn tưới");
            if (!retryAfterHold) _pumpStatus.Text = "Đã hủy lệnh tưới.";
        }
        catch (Exception exception)
        {
            _pendingPumpAction = null;
            _pumpStatus.Text = $"Không gửi được lệnh: {exception.Message}";
        }
        finally
        {
            _isSending = false;
            UpdateControlAvailability();
        }

        if (retryAfterHold) await SendPumpAsync(action, seconds, true);
    }

    private static string PumpWaitingText(string action) => action == "ON"
        ? "Đã gửi lệnh bật máy bơm. Đang chờ thiết bị xác nhận."
        : "Đã gửi lệnh tắt máy bơm. Đang chờ thiết bị xác nhận.";

    private async Task SendRelayAsync(int relayId, string action, int seconds)
    {
        await _api.SendRelayCommandAsync(_device.GardenId, _device.DeviceCode, relayId, action, seconds);
    }

    private static string SwitchLabel(string mode) => mode.ToUpperInvariant() switch
    {
        "OFF" => "TẮT",
        "MANUAL" => "THỦ CÔNG",
        _ => "TỰ ĐỘNG"
    };

    protected override Task LoadAsync() => Task.CompletedTask;
}
