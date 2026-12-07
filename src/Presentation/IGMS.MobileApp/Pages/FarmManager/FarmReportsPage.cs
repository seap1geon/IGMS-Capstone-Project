using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

/// <summary>Báo cáo vi khí hậu, tưới và cảnh báo (api/manager/reports), cùng số liệu với trang Báo cáo của WebAdmin.</summary>
public sealed class FarmReportsPage : ManagerSubPage
{
    private static readonly (string Label, TimeSpan Span)[] Periods =
    [
        ("24 giờ", TimeSpan.FromHours(24)),
        ("7 ngày", TimeSpan.FromDays(7)),
        ("30 ngày", TimeSpan.FromDays(30)),
        ("90 ngày", TimeSpan.FromDays(90))
    ];

    private readonly FarmManagerApi _api;
    private readonly SegmentedControl _period = new(Periods.Select(item => item.Label).ToList(), 1);
    private readonly Border _gardenSelector;
    private readonly Label _gardenLabel = ManagerUi.Body("", 14);
    private readonly Border _parcelSelector;
    private readonly Label _parcelLabel = ManagerUi.Body("", 14);
    private readonly VerticalStackLayout _filters = new() { Spacing = 10 };
    private readonly VerticalStackLayout _result = new() { Spacing = 12 };
    private readonly List<ReportGardenOption> _gardens = [];
    private int _selectedGardenIndex = -1;
    private int? _selectedParcelId;
    private string _selectedParcelName = "";
    private bool _ready;

    public FarmReportsPage(FarmManagerApi api) : base("Báo cáo vi khí hậu", "Độ ẩm, nhiệt độ, tưới và cảnh báo")
    {
        _api = api;
        _gardenSelector = WorkspaceDialogs.CreateSelectionField("Vườn", _gardenLabel, SelectGardenAsync);
        _parcelSelector = WorkspaceDialogs.CreateSelectionField("Lô", _parcelLabel, SelectParcelAsync);
        _filters.Children.Add(ManagerUi.Card(_gardenSelector, 12));
        _filters.Children.Add(ManagerUi.Card(_parcelSelector, 12));
        _filters.Children.Add(_period);
        _period.SelectionChanged += async (_, _) =>
            await WorkspaceDialogs.RunWithLoadingAsync("Đang tải báo cáo…", ReloadAsync);
    }

    protected override bool ReloadOnAppearing => false;

    protected override async Task LoadAsync()
    {
        _ready = false;
        var scope = await _api.GetReportScopeAsync();
        var selectedGardenId = _selectedGardenIndex >= 0 && _selectedGardenIndex < _gardens.Count
            ? _gardens[_selectedGardenIndex].Id
            : (int?)null;
        _gardens.Clear();
        _gardens.AddRange(scope.Gardens);
        _selectedGardenIndex = selectedGardenId.HasValue
            ? _gardens.FindIndex(garden => garden.Id == selectedGardenId.Value)
            : -1;
        if (_selectedGardenIndex < 0 || !_gardens[_selectedGardenIndex].Parcels.Any(parcel => parcel.Id == _selectedParcelId))
        {
            _selectedParcelId = null;
            _selectedParcelName = "";
        }
        UpdateFilterLabels();

        if (Body.Children.Count != 2 || Body.Children[0] != _filters)
        {
            Body.Children.Clear();
            Body.Children.Add(_filters);
            Body.Children.Add(_result);
        }
        _ready = true;
        await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        if (!_ready) return;
        _result.Children.Clear();
        _result.Children.Add(new ActivityIndicator { IsRunning = true, Color = ManagerUi.Primary, HeightRequest = 32 });

        var gardenId = _selectedGardenIndex >= 0 ? _gardens[_selectedGardenIndex].Id : (int?)null;
        var parcelId = gardenId.HasValue ? _selectedParcelId : null;
        var to = DateTime.UtcNow;
        var from = to - Periods[_period.SelectedIndex].Span;
        try
        {
            var summaryTask = _api.GetReportSummaryAsync(from, to, gardenId, parcelId);
            var seriesTask = _api.GetReportSeriesAsync(from, to, gardenId, parcelId);
            var summary = await summaryTask;
            var series = await seriesTask;
            _result.Children.Clear();
            RenderSummary(summary);
            RenderSeries(series);
        }
        catch (Exception exception)
        {
            _result.Children.Clear();
            _result.Children.Add(ManagerUi.Empty("Không tải được báo cáo", exception.Message));
        }
    }

    private async Task SelectGardenAsync()
    {
        if (!_ready) return;
        var choices = new List<string> { "Tất cả vườn đang quản lý" };
        choices.AddRange(_gardens.Select(garden => garden.Name));
        var choice = await ManagerUi.ChooseAsync("Chọn vườn", choices);
        if (choice is null) return;

        var selectedIndex = choice == choices[0] ? -1 : _gardens.FindIndex(garden => garden.Name == choice);
        if (selectedIndex == _selectedGardenIndex) return;
        _selectedGardenIndex = selectedIndex;
        _selectedParcelId = null;
        _selectedParcelName = "";
        UpdateFilterLabels();
        await ReloadAsync();
    }

    private async Task SelectParcelAsync()
    {
        if (!_ready || _selectedGardenIndex < 0) return;
        var garden = _gardens[_selectedGardenIndex];
        var choices = new List<string> { "Tất cả lô trong vườn" };
        choices.AddRange(garden.Parcels.Select(parcel => parcel.Name));
        var choice = await ManagerUi.ChooseAsync("Chọn lô", choices);
        if (choice is null) return;
        var selectedParcel = choice == choices[0] ? null : garden.Parcels.FirstOrDefault(parcel => parcel.Name == choice);
        var parcelId = selectedParcel?.Id;
        if (parcelId == _selectedParcelId) return;
        _selectedParcelId = parcelId;
        _selectedParcelName = selectedParcel?.Name ?? "Tất cả lô trong vườn";
        UpdateFilterLabels();
        await ReloadAsync();
    }

    private void UpdateFilterLabels()
    {
        _gardenLabel.Text = _selectedGardenIndex >= 0 ? _gardens[_selectedGardenIndex].Name : "Tất cả vườn đang quản lý";
        var gardenSelected = _selectedGardenIndex >= 0;
        _parcelSelector.IsEnabled = gardenSelected;
        _parcelSelector.Opacity = gardenSelected ? 1 : 0.55;
        _parcelLabel.Text = !gardenSelected ? "Chọn vườn trước" : string.IsNullOrEmpty(_selectedParcelName) ? "Tất cả lô trong vườn" : _selectedParcelName;
    }

    private void RenderSummary(ReportSummaryModel s)
    {
        _result.Children.Add(ManagerUi.Caption(
            $"{s.ScopeName} · {ManagerUi.LocalTime(s.PeriodStartUtc, "dd/MM HH:mm")} – {ManagerUi.LocalTime(s.PeriodEndUtc, "dd/MM HH:mm")} · {s.GardenCount} vườn, {s.ParcelCount} lô, {s.DeviceCount} thiết bị", 12));

        if (s.TelemetryCount == 0)
        {
            _result.Children.Add(ManagerUi.Empty("Chưa có số đo trong kỳ", "Thiết bị chưa gửi dữ liệu trong khoảng thời gian này. Chọn kỳ dài hơn hoặc kiểm tra kết nối thiết bị."));
        }

        var soilTone = s.AverageSoilMoisture switch
        {
            null => ManagerUi.Tone.Gray,
            >= 60 and <= 75 => ManagerUi.Tone.Ok,
            _ => ManagerUi.Tone.Warn
        };
        var optimalTone = s.OptimalClimatePercentage switch
        {
            null => ManagerUi.Tone.Gray,
            >= 70 => ManagerUi.Tone.Ok,
            >= 40 => ManagerUi.Tone.Warn,
            _ => ManagerUi.Tone.Danger
        };
        _result.Children.Add(ManagerUi.TwoColumns(new List<View>
        {
            ManagerUi.Kpi("Độ ẩm đất TB", ManagerUi.Number(s.AverageSoilMoisture), "%",
                $"Thấp nhất {ManagerUi.Number(s.MinSoilMoisture)}% · cao nhất {ManagerUi.Number(s.MaxSoilMoisture)}%. Tối ưu 60–75%.", soilTone),
            ManagerUi.Kpi("Nhiệt độ TB", ManagerUi.Number(s.AverageAirTemperature), "°C",
                $"Từ {ManagerUi.Number(s.MinAirTemperature)} đến {ManagerUi.Number(s.MaxAirTemperature)}°C.", ManagerUi.Tone.Info),
            ManagerUi.Kpi("Thời gian vi khí hậu tối ưu", ManagerUi.Number(s.OptimalClimatePercentage, "0"), "%",
                $"Ẩm không khí TB {ManagerUi.Number(s.AverageAirHumidity)}%.", optimalTone),
            ManagerUi.Kpi("Tưới", s.TotalIrrigationCount.ToString(), "lần",
                $"{ManagerUi.Number(s.TotalIrrigationMinutes)} phút · tự động {s.AutoIrrigationCount}, thủ công {s.ManualIrrigationCount}.", ManagerUi.Tone.Info),
            ManagerUi.Kpi("Cảnh báo", s.AlertCount.ToString(), "",
                $"Nguy cấp {s.CriticalAlertCount} · đã xử lý {s.AcknowledgedAlertCount}.", s.CriticalAlertCount > 0 ? ManagerUi.Tone.Danger : s.AlertCount > 0 ? ManagerUi.Tone.Warn : ManagerUi.Tone.Ok),
            ManagerUi.Kpi("Chất lượng dữ liệu", ManagerUi.Number(s.SensorDataQuality, "0"), "%",
                $"{s.TelemetryCount:N0} số đo trong kỳ.", s.SensorDataQuality is >= 80 ? ManagerUi.Tone.Ok : ManagerUi.Tone.Warn)
        }));
    }

    private void RenderSeries(ReportSeriesModel series)
    {
        _result.Children.Add(ManagerUi.SectionLabel(series.Granularity == "Hour" ? "Diễn biến theo giờ" : "Diễn biến theo ngày"));
        var points = series.Points.Where(point => point.Samples > 0 || point.IrrigationMinutes > 0).ToList();
        if (points.Count == 0)
        {
            _result.Children.Add(ManagerUi.Empty("Chưa có dữ liệu", "Kỳ báo cáo này chưa có số đo hoặc lần tưới nào."));
            return;
        }

        var maxIrrigation = Math.Max(1, points.Max(point => point.IrrigationMinutes));
        var table = new VerticalStackLayout { Spacing = 0 };
        table.Children.Add(HeaderRow());
        foreach (var point in points.OrderByDescending(point => point.Date))
        {
            var row = new Grid
            {
                Padding = new Thickness(0, 7),
                ColumnSpacing = 6,
                ColumnDefinitions =
                {
                    new ColumnDefinition(new GridLength(1.3, GridUnitType.Star)),
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(new GridLength(1.4, GridUnitType.Star))
                }
            };
            row.Add(ManagerUi.Body(point.Label, 12.5), 0, 0);
            row.Add(SoilCell(point.SoilMoisture), 1, 0);
            row.Add(ManagerUi.Body(point.AirTemperature.HasValue ? $"{ManagerUi.Number(point.AirTemperature)}°" : "--", 12.5), 2, 0);
            row.Add(IrrigationCell(point.IrrigationMinutes, maxIrrigation), 3, 0);
            table.Children.Add(row);
            table.Children.Add(new BoxView { HeightRequest = 1, Color = ManagerUi.Line });
        }
        _result.Children.Add(ManagerUi.Card(table, 12));
        _result.Children.Add(ManagerUi.Caption("Ô độ ẩm đất xanh là trong dải tối ưu 60–75%, hổ phách là ngoài dải. Ô trống là không có số đo.", 11.5));
    }

    private static Grid HeaderRow()
    {
        var grid = new Grid
        {
            BackgroundColor = ManagerUi.HeaderRow,
            Padding = new Thickness(0, 6),
            ColumnSpacing = 6,
            ColumnDefinitions =
            {
                new ColumnDefinition(new GridLength(1.3, GridUnitType.Star)),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(new GridLength(1.4, GridUnitType.Star))
            }
        };
        string[] titles = ["THỜI ĐIỂM", "ẨM ĐẤT", "NHIỆT", "TƯỚI (PHÚT)"];
        for (var i = 0; i < titles.Length; i++)
            grid.Add(new Label { Text = titles[i], FontSize = 10.5, FontAttributes = FontAttributes.Bold, TextColor = ManagerUi.Muted }, i, 0);
        return grid;
    }

    private static View SoilCell(double? value)
    {
        if (!value.HasValue) return ManagerUi.Body("--", 12.5);
        var tone = value.Value is >= 60 and <= 75 ? ManagerUi.Tone.Ok : ManagerUi.Tone.Warn;
        return ManagerUi.Chip($"{ManagerUi.Number(value)}%", tone);
    }

    private static View IrrigationCell(double minutes, double max)
    {
        var grid = new Grid { ColumnSpacing = 4, ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        var track = new Grid { HeightRequest = 6, VerticalOptions = LayoutOptions.Center };
        track.Add(new BoxView { Color = ManagerUi.GraySoft, CornerRadius = 3 });
        var ratio = Math.Clamp(minutes / max, 0, 1);
        if (ratio > 0)
        {
            var fill = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition(new GridLength(ratio, GridUnitType.Star)),
                    new ColumnDefinition(new GridLength(1 - ratio + 0.0001, GridUnitType.Star))
                }
            };
            fill.Add(new BoxView { Color = Color.FromArgb("#3B82F6"), CornerRadius = 3 }, 0, 0);
            track.Add(fill);
        }
        grid.Add(track, 0, 0);
        grid.Add(new Label { Text = ManagerUi.Number(minutes), FontSize = 12, TextColor = ManagerUi.Text, VerticalOptions = LayoutOptions.Center }, 1, 0);
        return grid;
    }
}
