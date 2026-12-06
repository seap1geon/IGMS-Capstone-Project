using System.Globalization;
using System.Text;
using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Layouts;

namespace IGMS.MobileApp;

public sealed class ReportsPage : WorkspaceTabView
{
    private readonly FarmerService _farmerService;
    private readonly RefreshView _refresh;
    private readonly OptionSelector _periodPicker;
    private readonly DatePicker _fromPicker;
    private readonly DatePicker _toPicker;
    private readonly OptionSelector _scopePicker;
    private readonly VerticalStackLayout _customDates;
    private readonly VerticalStackLayout _insights;
    private readonly VerticalStackLayout _parcelRows;
    private readonly VerticalStackLayout _irrigationRows;
    private readonly Label _gardenName;
    private readonly Label _periodLabel;
    private readonly Label _telemetryCount;
    private readonly Label _optimalValue;
    private readonly Label _soilValue;
    private readonly Label _soilRange;
    private readonly Label _temperatureValue;
    private readonly Label _temperatureRange;
    private readonly Label _humidityValue;
    private readonly Label _lightValue;
    private readonly Label _irrigationCount;
    private readonly Label _irrigationMinutes;
    private readonly Label _irrigationSource;
    private readonly Label _alertCount;
    private readonly Label _alertResolution;
    private readonly ClimateChartDrawable _chartDrawable = new();
    private readonly GraphicsView _chartView;
    private readonly List<(int? ParcelId, string? DeviceId, string Name)> _scopes = [];
    private readonly List<FarmerEnvironmentPoint> _points = [];
    private FarmerReportSummary? _summary;
    private bool _loading;
    private bool _reloadRequested;
    private bool _isPopulatingScopes;

    public ReportsPage(FarmerService farmerService)
    {
        _farmerService = farmerService;
        BackgroundColor = FarmerUi.Surface;
        _gardenName = FarmerUi.Label("📊 Báo cáo vườn", 24, FarmerUi.GreenDark, FontAttributes.Bold);
        _periodLabel = FarmerUi.Label("", 12, FarmerUi.Muted);
        _telemetryCount = FarmerUi.Label("--", 16, FarmerUi.Text, FontAttributes.Bold);
        _optimalValue = FarmerUi.Label("--", 27, FarmerUi.GreenDark, FontAttributes.Bold);
        _soilValue = FarmerUi.Label("--", 22, FarmerUi.GreenDark, FontAttributes.Bold);
        _soilRange = FarmerUi.Label("", 11, FarmerUi.Muted);
        _temperatureValue = FarmerUi.Label("--", 22, Color.FromArgb("#A86A0A"), FontAttributes.Bold);
        _temperatureRange = FarmerUi.Label("", 11, FarmerUi.Muted);
        _humidityValue = FarmerUi.Label("--", 22, Color.FromArgb("#007E9D"), FontAttributes.Bold);
        _lightValue = FarmerUi.Label("--", 22, Color.FromArgb("#CA8A04"), FontAttributes.Bold);
        _irrigationCount = FarmerUi.Label("-- lần", 24, Color.FromArgb("#45408C"), FontAttributes.Bold);
        _irrigationMinutes = FarmerUi.Label("-- phút", 16, FarmerUi.GreenDark, FontAttributes.Bold);
        _irrigationSource = FarmerUi.Label("Tự động -- · Thủ công --", 12, FarmerUi.Muted);
        _alertCount = FarmerUi.Label("--", 24, Color.FromArgb("#A04B00"), FontAttributes.Bold);
        _alertResolution = FarmerUi.Label("Đã xử lý --/--", 12, FarmerUi.Muted);

        _periodPicker = new OptionSelector { Title = "Khoảng thời gian", FontSize = 13, BackgroundColor = Colors.White };
        _periodPicker.Items.Add("24 giờ");
        _periodPicker.Items.Add("7 ngày");
        _periodPicker.Items.Add("30 ngày");
        _periodPicker.Items.Add("Tùy chỉnh");
        _periodPicker.SelectedIndex = 2;
        _periodPicker.SelectedIndexChanged += (_, _) =>
        {
            _customDates.IsVisible = _periodPicker.SelectedIndex == 3;
            if (_periodPicker.SelectedIndex != 3) _ = LoadWithPromptAsync();
        };
        _fromPicker = new DatePicker { Date = DateTime.Today.AddDays(-29), MaximumDate = DateTime.Today };
        _toPicker = new DatePicker { Date = DateTime.Today, MaximumDate = DateTime.Today };
        _customDates = new VerticalStackLayout
        {
            IsVisible = false,
            Spacing = 6,
            Children =
            {
                FarmerUi.Label("Chọn khoảng ngày (tối đa 92 ngày)", 12, FarmerUi.Muted),
                new HorizontalStackLayout { Spacing = 8, Children = { _fromPicker, _toPicker } }
            }
        };
        _fromPicker.DateSelected += (_, _) => { if (_periodPicker.SelectedIndex == 3) _ = LoadWithPromptAsync(); };
        _toPicker.DateSelected += (_, _) => { if (_periodPicker.SelectedIndex == 3) _ = LoadWithPromptAsync(); };

        _scopePicker = new OptionSelector { Title = "Toàn bộ vườn", FontSize = 13, BackgroundColor = Colors.White };
        _scopePicker.SelectedIndexChanged += (_, _) =>
        {
            if (!_isPopulatingScopes) _ = LoadWithPromptAsync();
        };

        var exportButton = new Button { Text = "Xuất CSV", FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = FarmerUi.GreenDark, BackgroundColor = FarmerUi.GreenSoft, CornerRadius = 18, Padding = new Thickness(14, 8) };
        exportButton.Clicked += OnExportClicked;
        var filterCard = FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                FilterSelectorsRow(),
                _customDates,
                exportButton
            }
        }, padding: 12);
        _periodPicker.HorizontalOptions = LayoutOptions.Fill;
        _scopePicker.HorizontalOptions = LayoutOptions.Fill;

        var optimalCard = FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 5,
            Children = { FarmerUi.Label("🌤️ KHÍ HẬU TỐI ƯU", 11, FarmerUi.Muted, FontAttributes.Bold), _optimalValue, FarmerUi.Label("Tỷ lệ bản ghi đạt khoảng nhiệt độ và độ ẩm phù hợp", 11, FarmerUi.Muted) }
        }, Color.FromArgb("#B6E2CE"), 14);
        var metrics = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
            ColumnSpacing = 10, RowSpacing = 10
        };
        AddMetric(metrics, 0, 0, "💧 ĐỘ ẨM ĐẤT TB", _soilValue, _soilRange, "#A9D8B3", "#2E7D32");
        AddMetric(metrics, 0, 1, "🌡️ NHIỆT ĐỘ TB", _temperatureValue, _temperatureRange, "#F0D59C", "#A86A0A");
        AddMetric(metrics, 1, 0, "💧 ĐỘ ẨM KHÔNG KHÍ", _humidityValue, FarmerUi.Label("Trung bình kỳ báo cáo", 11, FarmerUi.Muted), "#9BDDEB", "#007E9D");
        AddMetric(metrics, 1, 1, "☀️ ÁNH SÁNG TB", _lightValue, FarmerUi.Label("Cường độ chiếu sáng", 11, FarmerUi.Muted), "#FDE68A", "#CA8A04");
        AddMetric(metrics, 2, 0, "⚠️ SỰ CỐ", _alertCount, _alertResolution, "#F6C5BF", "#A04B00");
        AddMetric(metrics, 2, 1, "💦 TƯỚI THÀNH CÔNG", _irrigationCount, _irrigationMinutes, "#C8C2EA", "#6058BB");
        var climateCard = FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 10,
            Children =
            {
                new HorizontalStackLayout { Spacing = 8, Children = { FarmerUi.Label("🌡️ CHỈ SỐ MÔI TRƯỜNG", 12, FarmerUi.Muted, FontAttributes.Bold), _telemetryCount } },
                metrics
            }
        }, padding: 14);

        _chartView = new GraphicsView { Drawable = _chartDrawable, HeightRequest = 250, BackgroundColor = Colors.White };
        var chartCard = FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 10,
            Children =
            {
                FarmerUi.Label("📈 DIỄN BIẾN VI KHÍ HẬU & TƯỚI", 12, FarmerUi.Muted, FontAttributes.Bold),
                FarmerUi.Label("Xu hướng chuẩn hóa theo từng chỉ số", 11, FarmerUi.Muted),
                _chartView,
                BuildChartLegend()
            }
        }, padding: 14);

        _insights = new VerticalStackLayout { Spacing = 8 };
        _parcelRows = new VerticalStackLayout { Spacing = 8 };
        _irrigationRows = new VerticalStackLayout { Spacing = 8 };
        var body = new VerticalStackLayout
        {
            Padding = new Thickness(20, 18, 20, 28), Spacing = 14,
            Children =
            {
                new VerticalStackLayout { Spacing = 2, Children = { _gardenName, _periodLabel } },
                filterCard,
                optimalCard,
                climateCard,
                chartCard,
                SectionCard("💡 NHẬN XÉT THÔNG MINH", _insights),
                SectionCard("🌱 SO SÁNH CÁC LÔ", _parcelRows),
                SectionCard("💦 5 CHU KỲ TƯỚI GẦN ĐÂY", _irrigationRows),
                new Label { Text = "Báo cáo tổng hợp dữ liệu đã lưu. Các số liệu phụ thuộc vào cảm biến và nhật ký lệnh hiện có.", FontSize = 11, TextColor = FarmerUi.Muted, HorizontalTextAlignment = TextAlignment.Center }
            }
        };
        _refresh = FarmerUi.Refresh(new ScrollView { Content = body }, OnRefreshing);
        Content = _refresh;
        _ = LoadAsync();
    }

    private Grid FilterSelectorsRow()
    {
        var row = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 10,
            VerticalOptions = LayoutOptions.Center
        };
        row.Add(_periodPicker, 0, 0);
        row.Add(_scopePicker, 1, 0);
        return row;
    }

    public override Task OnTabSelectedAsync() => LoadAsync();

    private Task LoadWithPromptAsync() =>
        WorkspaceDialogs.RunWithLoadingAsync("Đang tải báo cáo…", LoadAsync);

    private static void AddMetric(Grid grid, int row, int column, string title, Label value, Label note, string stroke, string noteColor)
    {
        var card = FarmerUi.Card(new VerticalStackLayout { Spacing = 4, Children = { FarmerUi.Label(title, 10, FarmerUi.Muted, FontAttributes.Bold), value, note } }, Color.FromArgb(stroke), 12);
        Grid.SetRow(card, row); Grid.SetColumn(card, column); grid.Children.Add(card);
    }

    private static View SectionCard(string title, VerticalStackLayout content) => FarmerUi.Card(new VerticalStackLayout
    {
        Spacing = 10,
        Children = { FarmerUi.Label(title, 12, FarmerUi.Muted, FontAttributes.Bold), content }
    }, padding: 14);

    private View BuildChartLegend()
    {
        var legend = new FlexLayout { Wrap = FlexWrap.Wrap, Direction = FlexDirection.Row, JustifyContent = FlexJustify.SpaceBetween };
        foreach (var series in ClimateChartDrawable.Series)
        {
            var toggle = new Switch { IsToggled = true, OnColor = series.Color, Scale = 0.8 };
            toggle.Toggled += (_, e) => { _chartDrawable.VisibleSeries[series.Key] = e.Value; _chartView.Invalidate(); };
            legend.Children.Add(new HorizontalStackLayout { Spacing = 2, Children = { toggle, FarmerUi.Label(series.Name, 10, FarmerUi.Text) } });
        }
        return legend;
    }

    private async Task LoadAsync()
    {
        if (_loading)
        {
            _reloadRequested = true;
            return;
        }
        _loading = true;
        _refresh.IsRefreshing = true;
        try
        {
            do
            {
                _reloadRequested = false;
                await LoadSnapshotAsync();
            } while (_reloadRequested);
        }
        catch (Exception ex) { await WorkspaceDialogs.DisplayAlertAsync("Báo cáo", ex.Message, "Đóng"); }
        finally { _refresh.IsRefreshing = false; _loading = false; }
    }

    private async Task LoadSnapshotAsync()
    {
        var (from, to) = GetRange();
        if (to < from) throw new InvalidOperationException("Ngày kết thúc phải sau ngày bắt đầu.");
        if (to - from > TimeSpan.FromDays(92)) throw new InvalidOperationException("Khoảng báo cáo không được vượt quá 92 ngày.");

        var dashboard = await _farmerService.GetDashboardAsync();
        _gardenName.Text = dashboard.GardenName;
        PopulateScopes(dashboard);
        var scope = _scopePicker.SelectedIndex >= 0 && _scopePicker.SelectedIndex < _scopes.Count
            ? _scopes[_scopePicker.SelectedIndex]
            : _scopes.FirstOrDefault();
        var summaryTask = _farmerService.GetReportSummaryAsync(from, to, scope.ParcelId, scope.DeviceId);
        var pointsTask = _farmerService.GetEnvironmentReportAsync(from, to, scope.ParcelId, scope.DeviceId);
        await Task.WhenAll(summaryTask, pointsTask);
        _summary = await summaryTask;
        _points.Clear();
        _points.AddRange(await pointsTask);
        Render();
    }

    private (DateTime From, DateTime To) GetRange()
    {
        var now = DateTime.Now;
        return _periodPicker.SelectedIndex switch
        {
            0 => (now.AddHours(-24), now),
            1 => (now.AddDays(-7), now),
            3 => (_fromPicker.Date, _toPicker.Date.AddDays(1).AddTicks(-1)),
            _ => (now.AddDays(-30), now)
        };
    }

    private void PopulateScopes(FarmerDashboard dashboard)
    {
        var selected = _scopePicker.SelectedIndex >= 0 && _scopePicker.SelectedIndex < _scopes.Count ? _scopes[_scopePicker.SelectedIndex] : default;
        _isPopulatingScopes = true;
        try
        {
            _scopes.Clear();
            _scopes.Add((null, null, "Toàn bộ vườn"));
            foreach (var parcel in dashboard.Parcels ?? [])
                _scopes.Add((parcel.Id, null, $"Lô · {parcel.Name}"));
            foreach (var device in dashboard.Devices)
                _scopes.Add((null, device.DeviceCode, $"Trạm · {device.DeviceCode}"));
            _scopePicker.Items.Clear();
            foreach (var scope in _scopes) _scopePicker.Items.Add(scope.Name);
            var index = _scopes.FindIndex(scope => scope.ParcelId == selected.ParcelId && scope.DeviceId == selected.DeviceId && selected.Name is not null);
            _scopePicker.SelectedIndex = index < 0 ? 0 : index;
        }
        finally
        {
            _isPopulatingScopes = false;
        }
    }

    private void Render()
    {
        if (_summary is null) return;
        var from = _summary.PeriodStartUtc.ToLocalTime();
        var to = _summary.PeriodEndUtc.ToLocalTime();
        _periodLabel.Text = $"{from:dd/MM/yyyy HH:mm} – {to:dd/MM/yyyy HH:mm}";
        _telemetryCount.Text = $"{_summary.TelemetryCount:N0} bản ghi";
        _optimalValue.Text = _summary.OptimalClimatePercentage is null ? "--" : $"{_summary.OptimalClimatePercentage:F1}%";
        _soilValue.Text = Format(_summary.AverageSoilMoisture, "%");
        _soilRange.Text = $"Thấp {_summary.MinSoilMoisture?.ToString("F1") ?? "--"}% · Cao {_summary.MaxSoilMoisture?.ToString("F1") ?? "--"}%";
        _temperatureValue.Text = Format(_summary.AverageAirTemperature, "°C");
        _temperatureRange.Text = $"Thấp {_summary.MinAirTemperature?.ToString("F1") ?? "--"}° · Cao {_summary.MaxAirTemperature?.ToString("F1") ?? "--"}°C";
        _humidityValue.Text = Format(_summary.AverageAirHumidity, "%");
        _lightValue.Text = _summary.AverageLightLux is null ? "--" : $"{_summary.AverageLightLux:N0} lx";
        _irrigationCount.Text = $"{_summary.TotalIrrigationCount:N0} lần";
        _irrigationMinutes.Text = $"{_summary.TotalIrrigationMinutes:N1} phút";
        _irrigationSource.Text = $"Tự động {_summary.AutoIrrigationCount} · Thủ công {_summary.ManualIrrigationCount}";
        _alertCount.Text = $"{_summary.AlertCount:N0} cảnh báo";
        _alertResolution.Text = $"Xử lý {_summary.AcknowledgedAlertCount}/{_summary.AlertCount} · Độ tin cậy {_summary.SensorDataQuality?.ToString("F1") ?? "--"}%";

        _insights.Children.Clear();
        foreach (var insight in _summary.SmartInsights ?? [])
            _insights.Children.Add(FarmerUi.Card(FarmerUi.Label($"•  {insight}", 12, FarmerUi.Text), Color.FromArgb("#E0ECE0"), 10));
        if (_insights.Children.Count == 0) _insights.Children.Add(FarmerUi.Label("Chưa có nhận xét cho khoảng thời gian này.", 12, FarmerUi.Muted));

        _parcelRows.Children.Clear();
        foreach (var parcel in _summary.ParcelComparisons ?? [])
        {
            var row = new Grid
            {
                ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                ColumnSpacing = 8,
                Children =
                {
                    new VerticalStackLayout { Spacing = 3, Children = { FarmerUi.Label(parcel.ParcelName, 13, FarmerUi.Text, FontAttributes.Bold), FarmerUi.Label($"{parcel.DeviceCount} trạm · Đất {Format(parcel.AverageSoilMoisture, "%")} · {parcel.IrrigationCount} lần tưới · {parcel.AlertCount} cảnh báo", 11, FarmerUi.Muted) } },
                    FarmerUi.Label(parcel.Status, 11, parcel.IsLowestSoil ? Color.FromArgb("#B42318") : FarmerUi.Green, FontAttributes.Bold)
                }
            };
            row.SetColumn(row.Children[1], 1);
            var parcelCard = FarmerUi.Card(row, parcel.IsLowestSoil ? Color.FromArgb("#F6C5BF") : Color.FromArgb("#E0ECE0"), 10);
            parcelCard.GestureRecognizers.Add(new TapGestureRecognizer
            {
                Command = new Command(() =>
                {
                    var selectedIndex = _scopes.FindIndex(scope => scope.ParcelId == parcel.ParcelId);
                    if (selectedIndex >= 0) _scopePicker.SelectedIndex = selectedIndex;
                })
            });
            _parcelRows.Children.Add(parcelCard);
        }
        if (_parcelRows.Children.Count == 0) _parcelRows.Children.Add(FarmerUi.Label("Không có dữ liệu so sánh lô trong kỳ.", 12, FarmerUi.Muted));

        _irrigationRows.Children.Clear();
        foreach (var command in _summary.RecentIrrigations ?? [])
        {
            var source = command.CommandSource == "Automatic" ? "Tự động" : "Thủ công";
            var row = FarmerUi.Card(new VerticalStackLayout
            {
                Spacing = 3,
                Children =
                {
                    FarmerUi.Label(command.ParcelName ?? command.DeviceId, 13, FarmerUi.Text, FontAttributes.Bold),
                    FarmerUi.Label($"{command.CommandSentAt.ToLocalTime():dd/MM HH:mm} · {command.DurationSec / 60.0:N1} phút · {source} · {command.Status}", 11, FarmerUi.Muted)
                }
            }, Color.FromArgb("#E0ECE0"), 10);
            _irrigationRows.Children.Add(row);
        }
        if (_irrigationRows.Children.Count == 0) _irrigationRows.Children.Add(FarmerUi.Label("Không có chu kỳ tưới trong kỳ báo cáo.", 12, FarmerUi.Muted));

        _chartDrawable.Points = _points;
        _chartView.Invalidate();
    }

    private async void OnExportClicked(object? sender, EventArgs e)
    {
        if (_points.Count == 0)
        {
            await WorkspaceDialogs.DisplayAlertAsync("Xuất báo cáo", "Khoảng thời gian này chưa có dữ liệu để xuất.", "Đóng");
            return;
        }
        try
        {
            var csv = new StringBuilder();
            csv.AppendLine("Thời gian,Độ ẩm đất (%),Nhiệt độ (°C),Độ ẩm không khí (%),Ánh sáng (Lux),Thời lượng tưới (phút)");
            foreach (var point in _points)
                csv.AppendLine($"\"{point.Date.ToLocalTime():yyyy-MM-dd HH:mm}\",{point.SoilMoisture.ToString(CultureInfo.InvariantCulture)},{point.AirTemperature.ToString(CultureInfo.InvariantCulture)},{point.AirHumidity.ToString(CultureInfo.InvariantCulture)},{point.LightLux.ToString(CultureInfo.InvariantCulture)},{point.IrrigationMinutes.ToString(CultureInfo.InvariantCulture)}");
            var path = Path.Combine(FileSystem.CacheDirectory, "IGMS-farmer-report.csv");
            await File.WriteAllTextAsync(path, "\uFEFF" + csv, Encoding.UTF8);
            await Share.Default.RequestAsync(new ShareFileRequest("Chia sẻ báo cáo IGMS", new ShareFile(path, "text/csv")));
        }
        catch (Exception ex) { await WorkspaceDialogs.DisplayAlertAsync("Không thể xuất báo cáo", ex.Message, "Đóng"); }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();
    private static string Format(double? value, string unit) => value is null ? "--" : $"{value:F1}{unit}";

    private sealed class ClimateChartDrawable : IDrawable
    {
        public sealed record SeriesDefinition(string Key, string Name, Color Color, Func<FarmerEnvironmentPoint, double> Value);
        public static readonly SeriesDefinition[] Series =
        [
            new("soil", "Độ ẩm đất", Color.FromArgb("#059669"), p => p.SoilMoisture),
            new("temperature", "Nhiệt độ", Color.FromArgb("#D97706"), p => p.AirTemperature),
            new("humidity", "Độ ẩm khí", Color.FromArgb("#0284C7"), p => p.AirHumidity),
            new("irrigation", "Tưới", Color.FromArgb("#6366F1"), p => p.IrrigationMinutes)
        ];
        public IReadOnlyList<FarmerEnvironmentPoint> Points { get; set; } = [];
        public Dictionary<string, bool> VisibleSeries { get; } = Series.ToDictionary(series => series.Key, _ => true);

        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            var dark = MobileThemeStyler.IsDarkMode;
            canvas.FillColor = dark ? Color.FromArgb("#202920") : Colors.White;
            canvas.FillRectangle(dirtyRect);
            var left = 34f; var right = dirtyRect.Width - 8; var top = 12f; var bottom = dirtyRect.Height - 24f;
            canvas.StrokeColor = dark ? Color.FromArgb("#354436") : Color.FromArgb("#E5E7EB"); canvas.StrokeSize = 1;
            for (var i = 0; i <= 4; i++)
            {
                var y = top + (bottom - top) * i / 4;
                canvas.DrawLine(left, y, right, y);
                canvas.FontColor = dark ? Color.FromArgb("#AAB8AB") : Color.FromArgb("#98A2B3"); canvas.FontSize = 9;
                canvas.DrawString($"{100 - i * 25}%", 0, y - 6, left - 5, 12, HorizontalAlignment.Right, VerticalAlignment.Center);
            }
            if (Points.Count == 0)
            {
                canvas.FontColor = dark ? Color.FromArgb("#AAB8AB") : Color.FromArgb("#66756B"); canvas.FontSize = 13;
                canvas.DrawString("Chưa có dữ liệu trong khoảng thời gian này", left, top, right - left, bottom - top, HorizontalAlignment.Center, VerticalAlignment.Center);
                return;
            }
            foreach (var series in Series.Where(series => VisibleSeries[series.Key]))
            {
                var values = Points.Select(series.Value).ToArray();
                var maxScale = series.Key switch { "temperature" => 40d, "irrigation" => Math.Max(10, values.DefaultIfEmpty(0).Max()), _ => 100d };
                var path = new PathF();
                for (var i = 0; i < values.Length; i++)
                {
                    var x = left + (right - left) * (values.Length <= 1 ? 0.5f : i / (float)(values.Length - 1));
                    var y = bottom - Math.Clamp(values[i] / maxScale, 0, 1) * (bottom - top);
                    if (i == 0) path.MoveTo(x, (float)y); else path.LineTo(x, (float)y);
                }
                canvas.StrokeColor = series.Color; canvas.StrokeSize = 2.5f; canvas.DrawPath(path);
            }
            canvas.FontColor = dark ? Color.FromArgb("#AAB8AB") : Color.FromArgb("#66756B"); canvas.FontSize = 9;
            canvas.DrawString(Points[0].Date.ToLocalTime().ToString("dd/MM HH:mm"), left, bottom + 5, 100, 15, HorizontalAlignment.Left, VerticalAlignment.Center);
            canvas.DrawString(Points[^1].Date.ToLocalTime().ToString("dd/MM HH:mm"), right - 100, bottom + 5, 100, 15, HorizontalAlignment.Right, VerticalAlignment.Center);
        }
    }
}
