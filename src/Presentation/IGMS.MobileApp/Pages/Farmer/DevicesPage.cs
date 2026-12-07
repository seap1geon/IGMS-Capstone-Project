using System.Collections.ObjectModel;
using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public sealed class DevicesPage : WorkspaceTabView
{
    private static readonly TimeSpan AutoRefreshInterval = TimeSpan.FromSeconds(5);
    private readonly FarmerService _farmerService;
    private readonly TelemetryHubService _telemetryHub;
    private readonly ObservableCollection<FarmerDevice> _devices = [];
    private readonly List<FarmerDevice> _allDevices = [];
    private readonly Dictionary<int, FarmerParcelDetail> _parcelsById = [];
    private readonly List<(string Id, string Name)> _zoneOptions = [];
    private readonly SemaphoreSlim _loadLock = new(1, 1);
    private readonly RefreshView PageRefresh;
    private readonly CollectionView DevicesList;
    private readonly Label SummaryLabel;
    private readonly Label EmptyLabel;
    private readonly OptionSelector ZonePicker;
    private readonly OptionSelector StatusPicker;
    private readonly StyledSearchField DeviceSearch;
    private readonly Switch ManualIrrigationSwitch;
    private readonly Button EmergencyStopButton;
    private readonly CancellationTokenSource _lifetimeCts = new();
    private CancellationTokenSource? _autoRefreshCts;
    private string _selectedZone = "all";
    private string _searchQuery = string.Empty;
    private bool _manualEnabled = true;
    private bool _hasAssignedParcels;
    private bool _isVisible;

    public DevicesPage(FarmerService farmerService, TelemetryHubService telemetryHub)
    {
        _farmerService = farmerService;
        _telemetryHub = telemetryHub;
        BackgroundColor = FarmerUi.Surface;

        SummaryLabel = FarmerUi.Label("Đang tải thiết bị...", 13, FarmerUi.Muted);
        EmptyLabel = FarmerUi.Label("", 14, FarmerUi.Muted);
        EmptyLabel.HorizontalTextAlignment = TextAlignment.Center;
        EmptyLabel.Margin = new Thickness(0, 18);
        EmptyLabel.IsVisible = false;

        ManualIrrigationSwitch = new Switch { IsToggled = true, OnColor = FarmerUi.Green, ThumbColor = Colors.White, VerticalOptions = LayoutOptions.Center };
        ManualIrrigationSwitch.Toggled += OnManualSwitchToggled;
        EmergencyStopButton = new Button
        {
            Text = "Tắt khẩn cấp",
            FontSize = 12,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#B3261E"),
            BackgroundColor = Color.FromArgb("#FCE9E7"),
            CornerRadius = 18,
            Padding = new Thickness(12, 7),
            IsEnabled = false
        };
        EmergencyStopButton.Clicked += OnEmergencyStopClicked;
        var reloadButton = new Button
        {
            Text = "Làm mới",
            FontSize = 12,
            TextColor = FarmerUi.GreenDark,
            BackgroundColor = FarmerUi.GreenSoft,
            CornerRadius = 18,
            Padding = new Thickness(12, 7)
        };
        reloadButton.Clicked += async (_, _) => await LoadAsync(showError: true);

        ZonePicker = new OptionSelector { Title = "Tất cả lô", FontSize = 13, BackgroundColor = Colors.White };
        ZonePicker.SelectedIndexChanged += (_, _) =>
        {
            var index = ZonePicker.SelectedIndex;
            _selectedZone = index <= 0 || index >= _zoneOptions.Count ? "all" : _zoneOptions[index].Id;
            ApplyFilters();
        };
        StatusPicker = new OptionSelector { Title = "Tất cả trạng thái", FontSize = 13, BackgroundColor = Colors.White };
        StatusPicker.Items.Add("Tất cả trạng thái");
        StatusPicker.Items.Add("Trực tuyến");
        StatusPicker.Items.Add("Đang tưới");
        StatusPicker.Items.Add("Mất kết nối");
        StatusPicker.SelectedIndex = 0;
        StatusPicker.SelectedIndexChanged += (_, _) => ApplyFilters();

        DeviceSearch = new StyledSearchField { Placeholder = "Tìm mã thiết bị hoặc tên lô...", FontSize = 14 };
        DeviceSearch.TextChanged += (_, e) =>
        {
            _searchQuery = e.NewTextValue?.Trim() ?? string.Empty;
            ApplyFilters();
        };
        var resetButton = new Button
        {
            Text = "Đặt lại bộ lọc",
            FontSize = 12,
            TextColor = FarmerUi.Muted,
            BackgroundColor = Colors.White,
            BorderColor = Color.FromArgb("#D7E3D8"),
            BorderWidth = 1,
            CornerRadius = 10,
            Padding = new Thickness(12, 7)
        };
        resetButton.Clicked += (_, _) =>
        {
            _selectedZone = "all";
            _searchQuery = string.Empty;
            DeviceSearch.Text = string.Empty;
            ZonePicker.SelectedIndex = 0;
            StatusPicker.SelectedIndex = 0;
            ApplyFilters();
        };

        var zoneStatusGrid = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 10,
            VerticalOptions = LayoutOptions.Center,
            Children = { ZonePicker, StatusPicker }
        };
        zoneStatusGrid.SetColumn(StatusPicker, 1);
        var filterPanel = FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 10,
            Children =
            {
                zoneStatusGrid,
                DeviceSearch,
                resetButton
            }
        }, padding: 12);
        filterPanel.IsVisible = false;
        var filterButton = new Button
        {
            Text = "Bộ lọc  ▾",
            FontSize = 12,
            FontAttributes = FontAttributes.Bold,
            TextColor = FarmerUi.GreenDark,
            BackgroundColor = Colors.White,
            BorderColor = Color.FromArgb("#D7E3D8"),
            BorderWidth = 1,
            CornerRadius = 10,
            Padding = new Thickness(12, 8),
            HorizontalOptions = LayoutOptions.Start
        };
        filterButton.Clicked += (_, _) =>
        {
            filterPanel.IsVisible = !filterPanel.IsVisible;
            filterButton.Text = filterPanel.IsVisible ? "Bộ lọc  ▴" : "Bộ lọc  ▾";
        };

        var liveSummary = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 },
            BackgroundColor = Color.FromArgb("#E8F5E9"),
            Padding = new Thickness(12, 9),
            Content = new HorizontalStackLayout
            {
                Spacing = 8,
                Children =
                {
                    new Label { Text = "●", FontSize = 12, TextColor = FarmerUi.Green, VerticalOptions = LayoutOptions.Center },
                    SummaryLabel
                }
            }
        };

        var irrigationControls = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 10,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Border
                {
                    StrokeThickness = 0,
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
                    BackgroundColor = Color.FromArgb("#E8F5E9"),
                    Padding = new Thickness(9),
                    Content = new Label { Text = "💧", FontSize = 17, VerticalOptions = LayoutOptions.Center }
                },
                new VerticalStackLayout
                {
                    Spacing = 2,
                    VerticalOptions = LayoutOptions.Center,
                    Children =
                    {
                        FarmerUi.Label("Tưới thủ công", 13, FarmerUi.Text, FontAttributes.Bold),
                        FarmerUi.Label("Cho phép điều khiển từng thiết bị", 11, FarmerUi.Muted)
                    }
                },
                ManualIrrigationSwitch
            }
        };
        irrigationControls.SetColumn(irrigationControls.Children[1], 1);
        irrigationControls.SetColumn(ManualIrrigationSwitch, 2);

        var controlCard = FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 12,
            Children =
            {
                irrigationControls,
                new Grid
                {
                    ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
                    ColumnSpacing = 9,
                    Children = { EmergencyStopButton, reloadButton }
                }
            }
        }, padding: 14);
        controlCard.StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 18 };
        EmergencyStopButton.HorizontalOptions = LayoutOptions.Fill;
        reloadButton.HorizontalOptions = LayoutOptions.Fill;
        Grid.SetColumn(reloadButton, 1);

        var controlHeader = new VerticalStackLayout
        {
            Spacing = 14,
            Padding = new Thickness(18, 18, 18, 16),
            Children =
            {
                new VerticalStackLayout
                {
                    Spacing = 8,
                    Children =
                    {
                        new HorizontalStackLayout
                        {
                            Spacing = 9,
                            VerticalOptions = LayoutOptions.Center,
                            Children =
                            {
                                new Border
                                {
                                    StrokeThickness = 0,
                                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 },
                                    BackgroundColor = Color.FromArgb("#E8F5E9"),
                                    Padding = new Thickness(10),
                                    Content = new Label { Text = "📡", FontSize = 20, VerticalOptions = LayoutOptions.Center }
                                },
                                new VerticalStackLayout
                                {
                                    Spacing = 1,
                                    VerticalOptions = LayoutOptions.Center,
                                    Children =
                                    {
                                        new Label { Text = "Thiết bị & tưới", FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = FarmerUi.GreenDark },
                                        FarmerUi.Label("Theo dõi trạng thái và điều khiển", 12, FarmerUi.Muted)
                                    }
                                }
                            }
                        },
                        liveSummary
                    }
                },
                controlCard,
                filterButton,
                filterPanel
            }
        };
        DevicesList = new CollectionView
        {
            SelectionMode = SelectionMode.None,
            ItemsSource = _devices,
            ItemTemplate = MobileThemeStyler.CreateAdaptiveTemplate(CreateDeviceCard),
            Header = controlHeader,
            Footer = new VerticalStackLayout
            {
                Spacing = 8,
                Padding = new Thickness(20, 8, 20, 24),
                Children =
                {
                    EmptyLabel,
                    new Label
                    {
                        Text = "Chỉ điều khiển thủ công sau khi đã kiểm tra điều kiện thực địa.",
                        FontSize = 12,
                        TextColor = FarmerUi.Muted,
                        HorizontalTextAlignment = TextAlignment.Center
                    }
                }
            }
        };
        PageRefresh = FarmerUi.Refresh(DevicesList, OnRefreshing);
        Content = PageRefresh;
    }

    private View CreateDeviceCard()
    {
        var code = FarmerUi.Label("", 17, FarmerUi.GreenDark, FontAttributes.Bold);
        code.SetBinding(Label.TextProperty, new Binding(nameof(FarmerDevice.DeviceCode), stringFormat: "📡 {0}"));
        var deviceType = FarmerUi.Label("", 12, FarmerUi.Muted);
        deviceType.SetBinding(Label.TextProperty, new Binding(nameof(FarmerDevice.DeviceType), stringFormat: "{0}"));
        var parcelName = FarmerUi.Label("", 12, FarmerUi.GreenDark);
        parcelName.SetBinding(Label.TextProperty, nameof(FarmerDevice.ParcelDisplayName));

        var onlineLabel = FarmerUi.Label("", 11, FarmerUi.GreenDark, FontAttributes.Bold);
        onlineLabel.HorizontalTextAlignment = TextAlignment.Center;
        onlineLabel.VerticalTextAlignment = TextAlignment.Center;
        onlineLabel.SetBinding(Label.TextProperty, nameof(FarmerDevice.DeviceStatusText));
        onlineLabel.SetBinding(Label.TextColorProperty, nameof(FarmerDevice.DeviceStatusColor));
        MobileThemeStyler.ExcludeFromThemeStyling(onlineLabel, Label.TextColorProperty);
        var onlineBadge = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
            Padding = new Thickness(10, 6),
            MinimumWidthRequest = 94,
            HeightRequest = 32,
            VerticalOptions = LayoutOptions.Start,
            Content = onlineLabel
        };
        onlineBadge.SetBinding(BackgroundColorProperty, nameof(FarmerDevice.DeviceStatusBackground));
        MobileThemeStyler.ExcludeFromThemeStyling(onlineBadge, VisualElement.BackgroundColorProperty);
        var header = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8,
            Children =
            {
                new VerticalStackLayout
                {
                    Spacing = 3,
                    Children = { code, deviceType, parcelName }
                },
                onlineBadge
            }
        };
        Grid.SetColumn(onlineBadge, 1);

        var lastReading = FarmerUi.Label("Chưa có số đo", 11, FarmerUi.Muted);
        lastReading.SetBinding(Label.TextProperty, new Binding(nameof(FarmerDevice.LastReadingAt), converter: LastReadingTimeConverter.Instance));

        var diseaseWarning = new Button
        {
            FontSize = 11,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#9A3412"),
            BackgroundColor = Color.FromArgb("#FFF7ED"),
            BorderColor = Color.FromArgb("#FDBA74"),
            BorderWidth = 1,
            CornerRadius = 12,
            Padding = new Thickness(10, 7),
            HorizontalOptions = LayoutOptions.Fill
        };
        diseaseWarning.SetBinding(Button.TextProperty, nameof(FarmerDevice.DiseaseWarningText));
        diseaseWarning.SetBinding(IsVisibleProperty, nameof(FarmerDevice.HasDiseaseWarning));
        diseaseWarning.SetBinding(Button.CommandParameterProperty, nameof(FarmerDevice.ParcelId));
        diseaseWarning.Clicked += OnDiseaseWarningClicked;

        var primaryMetrics = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
            ColumnSpacing = 8,
            RowSpacing = 8
        };
        AddMeasure(primaryMetrics, 0, 0, "💧 ĐỘ ẨM ĐẤT", nameof(FarmerDevice.SoilMoisture), "{0:F1}%", "#ECFDF5");
        AddMeasure(primaryMetrics, 0, 1, "🌡️ NHIỆT ĐỘ", nameof(FarmerDevice.AirTemperature), "{0:F1}°C", "#FFFBEB");
        AddMeasure(primaryMetrics, 1, 0, "💧 ĐỘ ẨM KHÔNG KHÍ", nameof(FarmerDevice.AirHumidity), "{0:F1}%", "#ECFEFF");
        AddMeasure(primaryMetrics, 1, 1, "☀️ ÁNH SÁNG", nameof(FarmerDevice.LightLux), "{0:N0} lx", "#FEFCE8");

        var battery = FarmerUi.Label("--", 12, FarmerUi.Text, FontAttributes.Bold);
        battery.SetBinding(Label.TextProperty, new Binding(nameof(FarmerDevice.BatteryPct), stringFormat: "{0}%") { TargetNullValue = "--" });
        var signal = FarmerUi.Label("--", 12, FarmerUi.Text, FontAttributes.Bold);
        signal.SetBinding(Label.TextProperty, new Binding(nameof(FarmerDevice.RssiDbm), stringFormat: "{0} dBm") { TargetNullValue = "--" });
        var secondaryMetrics = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 9,
            Children = { SecondaryMetric("🔋 PIN", battery), SecondaryMetric("📶 TÍN HIỆU", signal) }
        };
        secondaryMetrics.SetColumn(secondaryMetrics.Children[1], 1);

        var irrigationLabel = FarmerUi.Label("", 11, FarmerUi.Muted, FontAttributes.Bold);
        irrigationLabel.SetBinding(Label.TextProperty, nameof(FarmerDevice.IrrigationStatusText));
        irrigationLabel.SetBinding(Label.TextColorProperty, nameof(FarmerDevice.IrrigationStatusColor));
        MobileThemeStyler.ExcludeFromThemeStyling(irrigationLabel, Label.TextColorProperty);
        var irrigationStatus = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
            Padding = new Thickness(10, 7),
            HeightRequest = 34,
            VerticalOptions = LayoutOptions.Center,
            HorizontalOptions = LayoutOptions.Start,
            Content = irrigationLabel
        };
        irrigationStatus.SetBinding(BackgroundColorProperty, nameof(FarmerDevice.IrrigationStatusBackground));
        MobileThemeStyler.ExcludeFromThemeStyling(irrigationStatus, VisualElement.BackgroundColorProperty);

        var stop = new Button
        {
            Text = "Tắt ngay",
            FontSize = 12,
            TextColor = Color.FromArgb("#B3261E"),
            BackgroundColor = Color.FromArgb("#FCE9E7"),
            CornerRadius = 18,
            Padding = new Thickness(10, 7)
        };
        stop.SetBinding(Button.CommandParameterProperty, nameof(FarmerDevice.DeviceCode));
        stop.SetBinding(IsVisibleProperty, nameof(FarmerDevice.IsIrrigating));
        stop.Clicked += OnStopIrrigationClicked;

        var control = new Button
        {
            Text = "Điều khiển",
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            TextColor = Colors.White,
            BackgroundColor = FarmerUi.Green,
            CornerRadius = 18,
            Padding = new Thickness(14, 8)
        };
        control.SetBinding(Button.CommandParameterProperty, nameof(FarmerDevice.DeviceCode));
        control.Clicked += OnDeviceControlClicked;

        var actions = new HorizontalStackLayout
        {
            Spacing = 7,
            HorizontalOptions = LayoutOptions.End,
            Children = { stop, control }
        };
        var footer = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8,
            VerticalOptions = LayoutOptions.Center,
            Children = { irrigationStatus, actions }
        };
        footer.SetColumn(actions, 1);

        var deviceCard = FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 10,
            Children =
            {
                header,
                new BoxView { HeightRequest = 1, BackgroundColor = Color.FromArgb("#E5ECE6") },
                diseaseWarning,
                lastReading,
                primaryMetrics,
                secondaryMetrics,
                footer
            }
        }, padding: 14);
        deviceCard.StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 18 };
        deviceCard.Margin = new Thickness(2, 0, 2, 2);
        return deviceCard;
    }

    private static View SecondaryMetric(string title, Label value) => FarmerUi.Card(new VerticalStackLayout
    {
        Spacing = 4,
        Children = { FarmerUi.Label(title, 9, FarmerUi.Muted, FontAttributes.Bold), value }
    }, Color.FromArgb("#E7EEE8"), 9);

    private static void AddMeasure(Grid grid, int row, int column, string title, string property, string format, string background)
    {
        var label = FarmerUi.Label(title, 10, FarmerUi.Muted, FontAttributes.Bold);
        label.LineBreakMode = LineBreakMode.TailTruncation;
        var value = FarmerUi.Label("--", 17, FarmerUi.Text, FontAttributes.Bold);
        value.SetBinding(Label.TextProperty, new Binding(property, stringFormat: format) { TargetNullValue = "--" });
        var tile = FarmerUi.Card(new VerticalStackLayout { Spacing = 4, Children = { label, value } }, Color.FromArgb("#E7EEE8"), 9);
        tile.BackgroundColor = Color.FromArgb(background);
        tile.MinimumHeightRequest = 74;
        Grid.SetRow(tile, row);
        Grid.SetColumn(tile, column);
        grid.Children.Add(tile);
    }

    public override async Task OnTabSelectedAsync()
    {
        await LoadAsync(showError: true);
        if (!_isVisible)
        {
            _isVisible = true;
            _telemetryHub.ReadingReceived += OnTelemetryReceived;
            _ = TryConnectAsync();
        }
        StartAutoRefresh();
    }

    public override void OnTabDeselected()
    {
        _isVisible = false;
        _telemetryHub.ReadingReceived -= OnTelemetryReceived;
        _autoRefreshCts?.Cancel();
        _autoRefreshCts?.Dispose();
        _autoRefreshCts = null;
        _ = StopHubAsync();
    }

    private void StartAutoRefresh()
    {
        if (_autoRefreshCts is not null) return;
        _autoRefreshCts = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCts.Token);
        _ = AutoRefreshAsync(_autoRefreshCts.Token);
    }

    private async Task AutoRefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            var refreshCounter = 0;
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
                await MainThread.InvokeOnMainThreadAsync(TickCountdowns);
                if (++refreshCounter >= 5)
                {
                    refreshCounter = 0;
                    await MainThread.InvokeOnMainThreadAsync(() => LoadAsync(showError: false));
                    if (!_telemetryHub.IsConnected) _ = TryConnectAsync();
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The devices tab is no longer visible.
        }
    }

    private void TickCountdowns()
    {
        foreach (var device in _allDevices.Where(device => device.IsIrrigating).ToList())
        {
            device.RemainingDurationSec--;
            if (device.RemainingDurationSec == 0)
                device.IsIrrigating = false;
        }
        UpdateSummary();
    }

    private async Task TryConnectAsync()
    {
        if (!_isVisible || _telemetryHub.IsConnected) return;
        try { await _telemetryHub.StartAsync(); }
        catch (Exception) { /* HTTP refresh remains available. */ }
    }

    private async Task StopHubAsync()
    {
        try { await _telemetryHub.StopAsync(); }
        catch (Exception) { /* A later tab selection will reconnect. */ }
    }

    private void OnTelemetryReceived(TelemetryReading reading)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (!_isVisible) return;
            var device = _allDevices.FirstOrDefault(item => string.Equals(item.DeviceCode, reading.DeviceId, StringComparison.OrdinalIgnoreCase));
            if (device is null) return;
            device.SoilMoisture = reading.SoilMoisture;
            device.AirTemperature = reading.AirTemp;
            device.AirHumidity = reading.AirHumidity;
            device.LightLux = reading.LightLux;
            device.BatteryPct = reading.BatteryPct;
            device.RssiDbm = reading.RssiDbm;
            if (reading.SwitchMode is not null) device.SwitchMode = reading.SwitchMode;
            if (reading.LightStatus is not null) device.LightStatus = reading.LightStatus;
            if (reading.PumpStatus is not null) device.IsIrrigating = string.Equals(reading.PumpStatus, "ON", StringComparison.OrdinalIgnoreCase);
            device.LastReadingAt = reading.Timestamp;
            ApplyFilters();
            UpdateSummary();
        });
    }

    private async Task LoadAsync(bool showError)
    {
        if (!await _loadLock.WaitAsync(0)) return;
        try
        {
            var dashboard = await _farmerService.GetDashboardAsync();
            _hasAssignedParcels = dashboard.Parcels is { Count: > 0 };
            _parcelsById.Clear();
            foreach (var parcel in dashboard.Parcels ?? []) _parcelsById[parcel.Id] = parcel;
            var previousZone = _selectedZone;
            var existing = _allDevices.ToDictionary(device => device.DeviceCode, StringComparer.OrdinalIgnoreCase);
            _allDevices.Clear();
            foreach (var incoming in dashboard.Devices)
            {
                incoming.GardenName = dashboard.GardenName;
                if (incoming.ParcelId is int incomingParcelId && _parcelsById.TryGetValue(incomingParcelId, out var parcel))
                {
                    var diseaseNames = parcel.ActiveDiseases ?? [];
                    incoming.DiseaseWarningText = string.Join(" · ", new[]
                    {
                        diseaseNames.Count > 0 ? $"Bệnh đang điều trị: {string.Join(", ", diseaseNames)}" : null,
                        parcel.HasDiseaseLock ? "Khóa tưới tự động" : null
                    }.Where(value => !string.IsNullOrWhiteSpace(value)));
                    incoming.HasDiseaseWarning = diseaseNames.Count > 0 || parcel.HasDiseaseLock;
                }
                if (existing.TryGetValue(incoming.DeviceCode, out var device))
                {
                    device.DeviceType = incoming.DeviceType;
                    device.Status = incoming.Status;
                    device.LastReadingAt = incoming.LastReadingAt;
                    device.SoilMoisture = incoming.SoilMoisture;
                    device.AirTemperature = incoming.AirTemperature;
                    device.AirHumidity = incoming.AirHumidity;
                    device.LightLux = incoming.LightLux;
                    device.BatteryPct = incoming.BatteryPct;
                    device.RssiDbm = incoming.RssiDbm;
                    device.ParcelId = incoming.ParcelId;
                    device.ParcelName = incoming.ParcelName;
                    device.GardenName = dashboard.GardenName;
                    device.IsIrrigating = incoming.IsIrrigating;
                    device.RemainingDurationSec = incoming.RemainingDurationSec;
                    device.SwitchMode = incoming.SwitchMode;
                    device.LightStatus = incoming.LightStatus;
                    device.LightThresholdLow = incoming.LightThresholdLow;
                    device.LightThresholdHigh = incoming.LightThresholdHigh;
                    device.IsAutoLightEnabled = incoming.IsAutoLightEnabled;
                    device.DiseaseWarningText = incoming.DiseaseWarningText;
                    device.HasDiseaseWarning = incoming.HasDiseaseWarning;
                    _allDevices.Add(device);
                }
                else
                {
                    _allDevices.Add(incoming);
                }
            }

            PopulateZones(previousZone);
            ApplyFilters();
            UpdateSummary();
        }
        catch (Exception ex)
        {
            if (showError)
                await WorkspaceDialogs.DisplayAlertAsync("Thiết bị", ex.Message, "Đóng");
        }
        finally
        {
            PageRefresh.IsRefreshing = false;
            _loadLock.Release();
        }
    }

    private void PopulateZones(string previousZone)
    {
        var zones = _allDevices
            .Where(device => device.ParcelId.HasValue || !string.IsNullOrWhiteSpace(device.ParcelName))
            .Select(device => (Id: device.ParcelId?.ToString() ?? device.ParcelName!, Name: device.ParcelName ?? $"Lô {device.ParcelId}"))
            .DistinctBy(zone => zone.Id)
            .OrderBy(zone => zone.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        _zoneOptions.Clear();
        _zoneOptions.Add(("all", "Tất cả lô"));
        _zoneOptions.AddRange(zones);
        ZonePicker.Items.Clear();
        ZonePicker.Items.Add($"Tất cả lô ({_allDevices.Count} thiết bị)");
        foreach (var zone in zones)
        {
            var count = _allDevices.Count(device =>
                string.Equals(device.ParcelId?.ToString(), zone.Id, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(device.ParcelName, zone.Name, StringComparison.OrdinalIgnoreCase));
            ZonePicker.Items.Add($"{zone.Name} ({count})");
        }
        var selectedIndex = _zoneOptions.FindIndex(zone => string.Equals(zone.Id, previousZone, StringComparison.OrdinalIgnoreCase));
        ZonePicker.SelectedIndex = selectedIndex < 0 ? 0 : selectedIndex;
        _selectedZone = _zoneOptions[ZonePicker.SelectedIndex].Id;
    }

    private void ApplyFilters()
    {
        var selectedStatus = StatusPicker.SelectedIndex switch
        {
            1 => "online",
            2 => "irrigating",
            3 => "offline",
            _ => "all"
        };
        var query = _searchQuery.Trim();
        var filtered = _allDevices.Where(device =>
        {
            var matchesZone = _selectedZone == "all" ||
                string.Equals(device.ParcelId?.ToString(), _selectedZone, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(device.ParcelName, _zoneOptions.FirstOrDefault(zone => zone.Id == _selectedZone).Name, StringComparison.OrdinalIgnoreCase);
            var matchesStatus = selectedStatus switch
            {
                "online" => device.IsOnline,
                "irrigating" => device.IsIrrigating,
                "offline" => !device.IsOnline,
                _ => true
            };
            var matchesSearch = string.IsNullOrWhiteSpace(query) ||
                FarmerUi.ContainsVietnamese(device.DeviceCode, query) ||
                FarmerUi.ContainsVietnamese(device.ParcelName, query) ||
                FarmerUi.ContainsVietnamese(device.DeviceType, query) ||
                FarmerUi.ContainsVietnamese(LocalizeDeviceType(device.DeviceType), query);
            return matchesZone && matchesStatus && matchesSearch;
        }).ToList();

        ReconcileVisibleDevices(filtered);
        EmptyLabel.IsVisible = filtered.Count == 0;
        EmptyLabel.Text = _allDevices.Count == 0
            ? (_hasAssignedParcels
                ? "Vườn này chưa có thiết bị IoT nào. Các trạm đo sau khi liên kết sẽ tự động xuất hiện tại đây."
                : "Bạn chưa được phân công quản lý lô nào nên chưa có thiết bị hiển thị. Vui lòng liên hệ Quản lý vườn để được giao lô.")
            : "Không tìm thấy thiết bị phù hợp. Hãy đổi bộ lọc hoặc từ khóa tìm kiếm.";
    }

    private void ReconcileVisibleDevices(IReadOnlyList<FarmerDevice> filtered)
    {
        for (var targetIndex = 0; targetIndex < filtered.Count; targetIndex++)
        {
            var target = filtered[targetIndex];
            if (targetIndex < _devices.Count && ReferenceEquals(_devices[targetIndex], target)) continue;

            var existingIndex = -1;
            for (var index = targetIndex + 1; index < _devices.Count; index++)
            {
                if (ReferenceEquals(_devices[index], target))
                {
                    existingIndex = index;
                    break;
                }
            }

            if (existingIndex >= 0) _devices.Move(existingIndex, targetIndex);
            else _devices.Insert(targetIndex, target);
        }

        while (_devices.Count > filtered.Count) _devices.RemoveAt(_devices.Count - 1);
    }

    private void UpdateSummary()
    {
        var onlineCount = _allDevices.Count(device => device.IsOnline);
        var irrigatingCount = _allDevices.Count(device => device.IsIrrigating);
        SummaryLabel.Text = $"{onlineCount}/{_allDevices.Count} thiết bị trực tuyến · {irrigatingCount} đang tưới · Cập nhật {DateTime.Now:HH:mm:ss}";
        EmergencyStopButton.IsEnabled = irrigatingCount > 0;
    }

    private async void OnManualSwitchToggled(object? sender, ToggledEventArgs e)
    {
        _manualEnabled = e.Value;
        await MainThread.InvokeOnMainThreadAsync(() => UpdateSummary());
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync(showError: true);

    private async void OnDeviceControlClicked(object? sender, EventArgs e)
    {
        var deviceCode = (sender as Button)?.CommandParameter as string;
        var device = _allDevices.FirstOrDefault(item => item.DeviceCode == deviceCode);
        if (device is null) return;
        await WorkspaceDialogs.PushPageAsync(new FarmerDeviceControlPage(_farmerService, _telemetryHub, device, _manualEnabled, () => LoadAsync(showError: false)));
    }

    private async void OnDiseaseWarningClicked(object? sender, EventArgs e)
    {
        if ((sender as Button)?.CommandParameter is not int parcelId) return;
        await WorkspaceDialogs.PushPageAsync(new FarmerDiseasesPage(_farmerService, parcelId));
    }

    private async void OnStopIrrigationClicked(object? sender, EventArgs e)
    {
        var deviceCode = (sender as Button)?.CommandParameter as string;
        var device = _allDevices.FirstOrDefault(item => item.DeviceCode == deviceCode);
        if (device is not null)
            await WorkspaceDialogs.PushPageAsync(new FarmerDeviceControlPage(_farmerService, _telemetryHub, device, _manualEnabled, () => LoadAsync(showError: false)));
    }

    private async void OnEmergencyStopClicked(object? sender, EventArgs e)
    {
        var activeDevices = _allDevices.Where(device => device.IsIrrigating).ToList();
        if (activeDevices.Count == 0) return;
        await WorkspaceDialogs.PushPageAsync(new FarmerEmergencyStopPage(_farmerService, activeDevices, () => LoadAsync(showError: false)));
    }

    private static string LocalizeDeviceType(string? type) => type?.Trim().ToLowerInvariant() switch
    {
        "sensornode" or "sensor" => "Trạm cảm biến",
        "actuatornode" or "actuator" => "Bộ điều khiển tưới",
        _ => type ?? string.Empty
    };
}

internal sealed class LastReadingTimeConverter : IValueConverter
{
    public static LastReadingTimeConverter Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture)
    {
        if (value is not DateTime timestamp) return "Chưa có số đo";

        var localTimestamp = TelemetryTimestamp.AsUtc(timestamp).ToLocalTime();
        return $"Cập nhật: {localTimestamp:dd/MM HH:mm:ss}";
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture)
        => throw new NotSupportedException();
}
