using System.Globalization;
using IGMS.MobileApp.Models;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

/// <summary>Light relay controls shared by Farmer and Farm Manager device screens.</summary>
public sealed class DeviceLightControlPanel : ContentView
{
    private readonly Entry _lowThreshold;
    private readonly Entry _highThreshold;
    private readonly Switch _autoLight;
    private readonly Picker _duration;
    private readonly List<int> _durationPresets;
    private readonly Entry _customSeconds;
    private readonly Button _onButton;
    private readonly Button _offButton;
    private readonly Button _saveButton;
    private readonly Label _status;
    private readonly Func<string, int, Task> _sendCommand;
    private readonly Func<double, double, bool, Task<string?>> _saveSettings;
    private readonly int _maxDurationSeconds;
    private readonly bool _serverAllowsStart;
    private bool _canStart;
    private bool _isOnline;
    private string _switchMode;
    private string _lightStatus;
    private double? _lightLux;
    private string? _pendingAction;
    private DateTime _pendingSinceUtc;
    private int _pendingDurationSeconds;
    private bool _canStop;
    private bool _busy;

    public DeviceLightControlPanel(
        string deviceCode,
        double? lightLux,
        string lightStatus,
        string switchMode,
        double lowThreshold,
        double highThreshold,
        bool autoLightEnabled,
        bool isOnline,
        bool canStart,
        Func<string, int, Task> sendCommand,
        Func<double, double, bool, Task<string?>> saveSettings,
        int maxDurationSeconds = 3600)
    {
        _sendCommand = sendCommand;
        _saveSettings = saveSettings;
        _maxDurationSeconds = Math.Clamp(maxDurationSeconds, 1, 3600);
        _switchMode = Normalize(switchMode, "AUTO");
        _lightStatus = Normalize(lightStatus, "OFF");
        _lightLux = lightLux;
        _isOnline = isOnline;
        _serverAllowsStart = canStart;
        _canStart = canStart && isOnline && _switchMode == "AUTO";
        _canStop = true;

        _lowThreshold = new Entry { Text = lowThreshold.ToString("0.#", CultureInfo.InvariantCulture), Keyboard = Keyboard.Numeric, Placeholder = "200", FontSize = 14 };
        _highThreshold = new Entry { Text = highThreshold.ToString("0.#", CultureInfo.InvariantCulture), Keyboard = Keyboard.Numeric, Placeholder = "500", FontSize = 14 };
        _autoLight = new Switch { IsToggled = autoLightEnabled, OnColor = Color.FromArgb("#2E7D32"), ThumbColor = Colors.White };
        _durationPresets = new[] { 30, 15 * 60, 30 * 60, 60 * 60 }.Where(seconds => seconds <= _maxDurationSeconds).ToList();
        if (_durationPresets.Count == 0) _durationPresets.Add(_maxDurationSeconds);
        _duration = new Picker { Title = "Thời lượng bật đèn", FontSize = 13, ItemsSource = _durationPresets.Select(FormatDuration).ToList(), SelectedIndex = 0 };
        _customSeconds = new Entry { Placeholder = $"Tùy chỉnh giây (1–{_maxDurationSeconds})", Keyboard = Keyboard.Numeric, FontSize = 13 };
        _status = new Label { FontSize = 12, TextColor = Color.FromArgb("#556B58"), LineBreakMode = LineBreakMode.WordWrap };
        _onButton = ActionButton("Bật đèn", Color.FromArgb("#F59E0B"), Colors.White);
        _offButton = ActionButton("Tắt đèn", Color.FromArgb("#F2F4F7"), Color.FromArgb("#344054"));
        _saveButton = ActionButton("Lưu và đồng bộ ngưỡng", Color.FromArgb("#FEF3C7"), Color.FromArgb("#92400E"));

        UpdateDeviceState(switchMode, lightStatus, lightLux, isOnline);

        _onButton.Clicked += async (_, _) => await SendAsync("ON");
        _offButton.Clicked += async (_, _) => await SendAsync("OFF");
        _saveButton.Clicked += async (_, _) => await SaveAsync();

        var thresholds = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 8,
            Children =
            {
                Field("Bật dưới (lx)", _lowThreshold),
                Field("Tắt từ (lx)", _highThreshold)
            }
        };
        thresholds.SetColumn(thresholds.Children[1], 1);

        var autoRow = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            Children =
            {
                new Label { Text = "Tự động bật/tắt theo ánh sáng", FontSize = 13, VerticalOptions = LayoutOptions.Center, TextColor = Color.FromArgb("#344054") },
                _autoLight
            }
        };
        autoRow.SetColumn(_autoLight, 1);

        var actionButtons = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 8,
            Children = { _onButton, _offButton }
        };

        Content = new Border
        {
            Stroke = Color.FromArgb("#FDE68A"),
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            BackgroundColor = Colors.White,
            Padding = 12,
            Content = new VerticalStackLayout
            {
                Spacing = 9,
                Children =
                {
                    new Label { Text = $"💡 Đèn quang hợp · {deviceCode}", FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#92400E") },
                    _status,
                    _duration,
                    _customSeconds,
                    actionButtons,
                    new BoxView { HeightRequest = 1, Color = Color.FromArgb("#F2E8C9") },
                    thresholds,
                    autoRow,
                    _saveButton
                }
            }
        };
        actionButtons.SetColumn(_offButton, 1);
    }

    public void UpdateDeviceState(string? switchMode, string? lightStatus, double? lightLux, bool isOnline, DateTime? observedAtUtc = null)
    {
        _switchMode = Normalize(switchMode, _switchMode);
        _lightStatus = Normalize(lightStatus, _lightStatus);
        _lightLux = lightLux;
        _isOnline = isOnline;
        _canStart = _serverAllowsStart && isOnline && _switchMode == "AUTO";
        var confirmationUpdated = false;

        if (_pendingAction is not null && observedAtUtc.HasValue &&
            TelemetryTimestamp.AsUtc(observedAtUtc.Value) >= _pendingSinceUtc)
        {
            if (_lightStatus == _pendingAction)
            {
                _status.Text = _pendingAction == "ON"
                    ? $"Đã xác nhận: đèn đang bật ({FormatDuration(_pendingDurationSeconds)})."
                    : "Đã xác nhận: đèn đã tắt.";
                _pendingAction = null;
                confirmationUpdated = true;
            }
            else if (DateTime.UtcNow - _pendingSinceUtc >= TimeSpan.FromSeconds(30))
            {
                _status.Text = $"Chưa nhận được xác nhận đèn {_pendingAction} từ thiết bị.";
                _pendingAction = null;
                confirmationUpdated = true;
            }
        }

        var lightIsOn = _lightStatus == "ON";
        UpdateOnButtonAppearance(lightIsOn);
        _onButton.IsEnabled = !_busy && _pendingAction is null && _canStart && !lightIsOn;
        _offButton.IsEnabled = !_busy && _pendingAction is null && _canStop && _lightStatus == "ON";
        if (_pendingAction is null && observedAtUtc.HasValue && !confirmationUpdated)
            _status.Text = CurrentStatusText();
        else if (_pendingAction is null && string.IsNullOrWhiteSpace(_status.Text))
            _status.Text = CurrentStatusText();
        else if (_pendingAction is null && !observedAtUtc.HasValue && !_busy)
            _status.Text = CurrentStatusText();
    }

    private async Task SendAsync(string action)
    {
        if (_busy) return;
        var duration = SelectedDurationSeconds();
        if (action == "ON" && (!_isOnline || _switchMode != "AUTO" || !_canStart))
        {
            UpdateDeviceState(_switchMode, _lightStatus, _lightLux, _isOnline);
            return;
        }
        if (action == "ON" && (duration < 1 || duration > _maxDurationSeconds))
        {
            _status.Text = $"Thời lượng đèn phải từ 1 đến {_maxDurationSeconds} giây.";
            return;
        }

        _busy = true;
        _pendingAction = action;
        _pendingSinceUtc = DateTime.UtcNow;
        _pendingDurationSeconds = duration;
        SetButtonsEnabled(false);
        _status.Text = WaitingText(action, duration);
        try
        {
            await _sendCommand(action, action == "ON" ? duration : 1);
            if (_pendingAction is not null) _status.Text = WaitingText(action, duration);
        }
        catch (Exception exception)
        {
            _pendingAction = null;
            _status.Text = $"Không gửi được lệnh: {exception.Message}";
            SetButtonsEnabled(true);
        }
        finally
        {
            _busy = false;
            SetButtonsEnabled(true);
        }
    }

    private async Task SaveAsync()
    {
        if (_busy) return;
        if (!double.TryParse(_lowThreshold.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var low) ||
            !double.TryParse(_highThreshold.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var high) ||
            low < 10 || high > 100000 || low >= high)
        {
            _status.Text = "Ngưỡng không hợp lệ: nhập từ 10 lx trở lên và ngưỡng bật phải nhỏ hơn ngưỡng tắt.";
            return;
        }

        _busy = true;
        _saveButton.IsEnabled = false;
        try
        {
            var message = await _saveSettings(low, high, _autoLight.IsToggled);
            _status.Text = string.IsNullOrWhiteSpace(message) ? "Đã lưu và gửi cấu hình xuống thiết bị." : message;
        }
        catch (Exception exception)
        {
            _status.Text = $"Không lưu được cấu hình: {exception.Message}";
        }
        finally
        {
            _busy = false;
            _saveButton.IsEnabled = true;
        }
    }

    private int SelectedDurationSeconds()
    {
        var preset = _duration.SelectedIndex >= 0 && _duration.SelectedIndex < _durationPresets.Count
            ? _durationPresets[_duration.SelectedIndex]
            : _durationPresets[0];
        return string.IsNullOrWhiteSpace(_customSeconds.Text) ? preset
            : int.TryParse(_customSeconds.Text, out var custom) ? custom : -1;
    }

    private void SetButtonsEnabled(bool enabled)
    {
        var lightIsOn = _lightStatus == "ON";
        UpdateOnButtonAppearance(lightIsOn);
        _onButton.IsEnabled = enabled && _pendingAction is null && _canStart && !lightIsOn;
        _offButton.IsEnabled = enabled && _pendingAction is null && _canStop && _lightStatus == "ON";
    }

    private void UpdateOnButtonAppearance(bool lightIsOn)
    {
        _onButton.Text = lightIsOn ? "Đèn đang bật" : "Bật đèn";
        _onButton.BackgroundColor = lightIsOn ? Color.FromArgb("#15803D") : Color.FromArgb("#F59E0B");
        _onButton.TextColor = Colors.White;
    }

    private string CurrentStatusText() => !_isOnline
        ? "Thiết bị chưa trực tuyến. Lệnh điều khiển từ xa bị khóa."
        : _switchMode != "AUTO"
            ? $"Công tắc tủ điện đang ở nấc {SwitchLabel(_switchMode)}. Chuyển công tắc vật lý sang TỰ ĐỘNG để điều khiển từ xa."
            : _lightStatus == "ON"
                ? $"Đèn đang bật · {LuxText(_lightLux)} · công tắc TỰ ĐỘNG."
                : $"Đèn đang tắt · {LuxText(_lightLux)} · công tắc TỰ ĐỘNG.";

    private static string WaitingText(string action, int seconds) => action == "ON"
        ? $"Đã gửi lệnh bật đèn ({FormatDuration(seconds)}). Đang chờ thiết bị xác nhận."
        : "Đã gửi lệnh tắt đèn. Đang chờ thiết bị xác nhận.";

    private static View Field(string label, Entry entry) => new VerticalStackLayout
    {
        Spacing = 3,
        Children =
        {
            new Label { Text = label, FontSize = 11, TextColor = Color.FromArgb("#667085") },
            entry
        }
    };

    private static Button ActionButton(string text, Color background, Color foreground) => new()
    {
        Text = text,
        FontSize = 13,
        FontAttributes = FontAttributes.Bold,
        BackgroundColor = background,
        TextColor = foreground,
        CornerRadius = 10,
        Padding = new Thickness(10, 10)
    };

    private static string SwitchLabel(string mode) => mode switch
    {
        "OFF" => "TẮT",
        "MANUAL" => "THỦ CÔNG",
        _ => "TỰ ĐỘNG"
    };

    private static string Normalize(string? value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value.Trim().ToUpperInvariant();

    private static string LuxText(double? value) => value.HasValue ? $"{value.Value:0} lx" : "chưa có số đo ánh sáng";
    private static string FormatDuration(int seconds) => seconds >= 60 ? $"{seconds / 60} phút" : $"{seconds} giây";
}
