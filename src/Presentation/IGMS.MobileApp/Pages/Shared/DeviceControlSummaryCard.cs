using IGMS.MobileApp.Models;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed record DeviceControlSummaryState(
    string DeviceName,
    string DeviceType,
    string Location,
    bool IsOnline,
    string SwitchMode,
    string PumpStatus,
    string LightStatus,
    double? SoilMoisture,
    double? AirTemperature,
    double? AirHumidity,
    double? LightLux,
    int? BatteryPct,
    int? RssiDbm,
    DateTime? LastReadingAt);

/// <summary>Identical device identity, relay status, and live sensor summary for both farming roles.</summary>
public sealed class DeviceControlSummaryCard : ContentView
{
    private readonly Label _name = new() { FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20") };
    private readonly Label _description = new() { FontSize = 12, TextColor = Color.FromArgb("#66756B"), LineBreakMode = LineBreakMode.WordWrap };
    private readonly Label _connectivity = new() { FontSize = 11, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center };
    private readonly Label _switchMode = new() { FontSize = 11, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center };
    private readonly Label _pumpStatus = new() { FontSize = 11, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center };
    private readonly Label _lightStatus = new() { FontSize = 11, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center };
    private readonly Label _soil = MetricValue();
    private readonly Label _temperature = MetricValue();
    private readonly Label _humidity = MetricValue();
    private readonly Label _lux = MetricValue();
    private readonly Label _battery = MetricValue();
    private readonly Label _rssi = MetricValue();
    private readonly Label _lastSeen = MetricValue();
    private readonly Border _connectivityBadge;
    private readonly Border _switchBadge;
    private readonly Border _pumpBadge;
    private readonly Border _lightBadge;

    public DeviceControlSummaryCard(DeviceControlSummaryState state)
    {
        _connectivityBadge = StatusBadge(_connectivity);
        _switchBadge = StatusBadge(_switchMode);
        _pumpBadge = StatusBadge(_pumpStatus);
        _lightBadge = StatusBadge(_lightStatus);

        var statuses = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
            ColumnSpacing = 7,
            RowSpacing = 7,
            Children = { _connectivityBadge, _switchBadge, _pumpBadge, _lightBadge }
        };
        statuses.SetColumn(_switchBadge, 1);
        statuses.SetRow(_pumpBadge, 1);
        statuses.SetColumn(_lightBadge, 1);
        statuses.SetRow(_lightBadge, 1);

        var readings = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto)
            },
            ColumnSpacing = 8,
            RowSpacing = 8
        };
        readings.Add(Metric("Độ ẩm đất", _soil), 0, 0);
        readings.Add(Metric("Nhiệt độ", _temperature), 1, 0);
        readings.Add(Metric("Độ ẩm không khí", _humidity), 0, 1);
        readings.Add(Metric("Ánh sáng", _lux), 1, 1);
        readings.Add(Metric("Pin", _battery), 0, 2);
        readings.Add(Metric("Tín hiệu", _rssi), 1, 2);
        readings.Add(Metric("Cập nhật gần nhất", _lastSeen), 0, 3);
        readings.SetColumnSpan(readings.Children[^1], 2);

        Content = new Border
        {
            Stroke = Color.FromArgb("#CFE3D0"),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            BackgroundColor = Colors.White,
            Padding = 14,
            Content = new VerticalStackLayout
            {
                Spacing = 10,
                Children =
                {
                    _name,
                    _description,
                    new BoxView { HeightRequest = 1, Color = Color.FromArgb("#E4ECE5") },
                    statuses,
                    readings
                }
            }
        };
        Update(state);
    }

    public void Update(DeviceControlSummaryState state)
    {
        _name.Text = state.DeviceName;
        _description.Text = $"{(string.IsNullOrWhiteSpace(state.DeviceType) ? "Thiết bị IoT" : state.DeviceType)} · {state.Location}";
        SetBadge(_connectivityBadge, _connectivity, state.IsOnline ? "● Trực tuyến" : "● Mất kết nối", state.IsOnline);

        var mode = Normalize(state.SwitchMode, "AUTO");
        SetBadge(_switchBadge, _switchMode, $"Công tắc · {SwitchLabel(mode)}", mode == "AUTO");
        var pumpOn = Normalize(state.PumpStatus, "OFF") == "ON";
        SetBadge(_pumpBadge, _pumpStatus, $"Máy bơm · {(pumpOn ? "ĐANG BẬT" : "ĐANG TẮT")}", pumpOn);
        var lightOn = Normalize(state.LightStatus, "OFF") == "ON";
        SetBadge(_lightBadge, _lightStatus, $"Đèn · {(lightOn ? "ĐANG BẬT" : "ĐANG TẮT")}", lightOn);

        _soil.Text = Format(state.SoilMoisture, "%");
        _temperature.Text = Format(state.AirTemperature, "°C");
        _humidity.Text = Format(state.AirHumidity, "%");
        _lux.Text = state.LightLux.HasValue ? $"{state.LightLux.Value:N0} lx" : "--";
        _battery.Text = state.BatteryPct.HasValue ? $"{state.BatteryPct}%" : "--";
        _rssi.Text = state.RssiDbm.HasValue ? $"{state.RssiDbm} dBm" : "--";
        _lastSeen.Text = state.LastReadingAt.HasValue
            ? TelemetryTimestamp.AsUtc(state.LastReadingAt.Value).ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss")
            : "Chưa có số đo";
    }

    private static Border StatusBadge(Label label) => new()
    {
        StrokeThickness = 0,
        StrokeShape = new RoundRectangle { CornerRadius = 9 },
        Padding = new Thickness(7, 8),
        Content = label
    };

    private static void SetBadge(Border badge, Label label, string text, bool positive)
    {
        label.Text = text;
        label.TextColor = positive ? Color.FromArgb("#176B3A") : Color.FromArgb("#9A3412");
        badge.BackgroundColor = positive ? Color.FromArgb("#E7F5EA") : Color.FromArgb("#FFF1E8");
    }

    private static View Metric(string title, Label value) => new Border
    {
        Stroke = Color.FromArgb("#E3ECE4"),
        StrokeShape = new RoundRectangle { CornerRadius = 10 },
        Padding = new Thickness(10, 8),
        Content = new VerticalStackLayout
        {
            Spacing = 2,
            Children =
            {
                new Label { Text = title, FontSize = 10.5, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#66756B") },
                value
            }
        }
    };

    private static Label MetricValue() => new()
    {
        Text = "--",
        FontSize = 15,
        FontAttributes = FontAttributes.Bold,
        TextColor = Color.FromArgb("#182A1D"),
        LineBreakMode = LineBreakMode.TailTruncation
    };

    private static string Format(double? value, string unit) => value.HasValue ? $"{value.Value:0.#}{unit}" : "--";
    private static string Normalize(string? value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value.Trim().ToUpperInvariant();
    private static string SwitchLabel(string mode) => mode switch
    {
        "OFF" => "TẮT",
        "MANUAL" => "THỦ CÔNG",
        _ => "TỰ ĐỘNG"
    };
}
