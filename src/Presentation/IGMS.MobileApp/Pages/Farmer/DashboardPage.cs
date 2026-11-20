using IGMS.MobileApp.Services;
using IGMS.MobileApp.Models;

namespace IGMS.MobileApp;

public sealed class DashboardPage : WorkspaceTabView
{
    private static readonly TimeSpan AutoRefreshInterval = TimeSpan.FromSeconds(5);
    private readonly FarmerService _farmerService;
    private readonly TelemetryHubService _telemetryHub;
    private readonly SemaphoreSlim _loadLock = new(1, 1);
    private bool _hasLoaded;
    private bool _isVisible;
    private CancellationTokenSource? _autoRefreshCts;
    private readonly RefreshView PageRefresh;
    private readonly Label GardenLabel;
    private readonly Label StatusLabel;
    private readonly Label SoilLabel;
    private readonly Label TemperatureLabel;
    private readonly Label HumidityLabel;
    private readonly Label SystemHealthLabel;
    private readonly Label AlertsLabel;
    private readonly Label DevicesSummaryLabel;
    private readonly Label ParcelCountLabel;
    private readonly VerticalStackLayout ParcelsList;

    public DashboardPage(FarmerService farmerService, TelemetryHubService telemetryHub)
    {
        _farmerService = farmerService;
        _telemetryHub = telemetryHub;
        BackgroundColor = FarmerUi.Surface;

        GardenLabel = new Label { FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = Colors.White };
        StatusLabel = FarmerUi.Label("Đang kết nối luồng cảm biến...", 12, Color.FromArgb("#D1FAE5"));
        SoilLabel = FarmerUi.Label("--", 27, FarmerUi.GreenDark, FontAttributes.Bold);
        TemperatureLabel = FarmerUi.Label("--", 27, Color.FromArgb("#A86A0A"), FontAttributes.Bold);
        HumidityLabel = FarmerUi.Label("--", 27, Color.FromArgb("#007E9D"), FontAttributes.Bold);
        SystemHealthLabel = FarmerUi.Label("-- / --", 25, Color.FromArgb("#4F46E5"), FontAttributes.Bold);
        AlertsLabel = FarmerUi.Label("Đang tải cảnh báo...", 14, Color.FromArgb("#62420B"));
        DevicesSummaryLabel = FarmerUi.Label("Đang tải thiết bị...", 18, FarmerUi.GreenDark, FontAttributes.Bold);
        ParcelCountLabel = FarmerUi.Label("0 lô", 12, FarmerUi.GreenDark, FontAttributes.Bold);
        ParcelsList = new VerticalStackLayout { Spacing = 10 };

        var greeting = FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 4,
            Children =
            {
                FarmerUi.Label("☀️  TỔNG QUAN NHÀ NÔNG", 12, Color.FromArgb("#C8E6C9"), FontAttributes.Bold),
                GardenLabel,
                FarmerUi.Label("Theo dõi vi khí hậu và tình trạng thiết bị tại vườn của bạn.", 14, Colors.White),
                StatusLabel,
                FarmerUi.Label("⟳  Cập nhật mỗi 5 giây", 10, Color.FromArgb("#D1FAE5"))
            }
        }, FarmerUi.GreenDark, 18);
        greeting.BackgroundColor = FarmerUi.GreenDark;

        var metrics = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
            ColumnSpacing = 12,
            RowSpacing = 12
        };
        AddDashboardMetric(metrics, 0, 0, "ĐỘ ẨM ĐẤT TB", SoilLabel, "Độ ẩm đất", "#A9D8B3", "#2E7D32");
        AddDashboardMetric(metrics, 0, 1, "NHIỆT ĐỘ TB", TemperatureLabel, "Nhiệt độ không khí", "#F0D59C", "#A86A0A");
        AddDashboardMetric(metrics, 1, 0, "ĐỘ ẨM KHÍ TB", HumidityLabel, "Độ ẩm không khí", "#9BDDEB", "#007E9D");
        var healthCard = FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 5,
            Children =
            {
                FarmerUi.Label("SỨC KHỎE HỆ THỐNG", 11, FarmerUi.Muted, FontAttributes.Bold),
                SystemHealthLabel,
                FarmerUi.Label("Thiết bị đang hoạt động", 12, Color.FromArgb("#4F46E5"))
            }
        }, Color.FromArgb("#C7D2FE"), 14);
        Grid.SetRow(healthCard, 1);
        Grid.SetColumn(healthCard, 1);
        metrics.Children.Add(healthCard);

        var alertsCard = FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 5,
            Children =
            {
                FarmerUi.Label("CẦN CHÚ Ý", 11, Color.FromArgb("#8A5700"), FontAttributes.Bold),
                AlertsLabel
            }
        }, Color.FromArgb("#F0D59C"), 15);
        alertsCard.BackgroundColor = Color.FromArgb("#FFF8E9");

        var devicesCard = FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                FarmerUi.Label("THIẾT BỊ HOẠT ĐỘNG", 11, FarmerUi.Muted, FontAttributes.Bold),
                DevicesSummaryLabel,
                FarmerUi.Label("Mở tab Thiết bị để xem danh sách và điều khiển thiết bị.", 13, FarmerUi.Muted)
            }
        }, padding: 16);

        var parcelHeader = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 10,
            VerticalOptions = LayoutOptions.Center
        };
        var parcelHeaderIcon = FarmerUi.Label("▦", 22, FarmerUi.Green, FontAttributes.Bold);
        var parcelHeaderText = new VerticalStackLayout
        {
            Spacing = 2,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                FarmerUi.Label("QUẢN LÝ LÔ CANH TÁC", 14, FarmerUi.Text, FontAttributes.Bold),
                FarmerUi.Label("Tổng quan vi khí hậu từng phân khu", 12, FarmerUi.Muted)
            }
        };
        parcelHeader.Add(parcelHeaderIcon, 0, 0);
        parcelHeader.Add(parcelHeaderText, 1, 0);
        parcelHeader.Add(ParcelCountLabel, 2, 0);
        ParcelCountLabel.HorizontalTextAlignment = TextAlignment.End;

        var parcelsCard = FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 12,
            Children =
            {
                parcelHeader,
                new BoxView { HeightRequest = 1, BackgroundColor = Color.FromArgb("#E0ECE0") },
                ParcelsList
            }
        }, padding: 16);

        var body = new VerticalStackLayout
        {
            Padding = new Thickness(20, 18, 20, 28),
            Spacing = 16,
            Children = { greeting, metrics, parcelsCard, alertsCard, devicesCard }
        };
        PageRefresh = FarmerUi.Refresh(new ScrollView { Content = body }, OnRefreshing);
        Content = PageRefresh;
    }

    private static void AddDashboardMetric(Grid grid, int row, int column, string title, Label value, string note, string stroke, string noteColor)
    {
        var card = FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 5,
            Children = { FarmerUi.Label(title, 11, FarmerUi.Muted, FontAttributes.Bold), value, FarmerUi.Label(note, 12, Color.FromArgb(noteColor)) }
        }, Color.FromArgb(stroke), 14);
        Grid.SetRow(card, row);
        Grid.SetColumn(card, column);
        grid.Children.Add(card);
    }

    public override async Task OnTabSelectedAsync()
    {
        if (!_hasLoaded)
        {
            _hasLoaded = true;
            await LoadTelemetryAsync();
        }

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
        StopAutoRefresh();
        _ = StopHubAsync();
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadTelemetryAsync();

    private void StartAutoRefresh()
    {
        if (_autoRefreshCts is not null) return;
        _autoRefreshCts = new CancellationTokenSource();
        _ = AutoRefreshAsync(_autoRefreshCts.Token);
    }

    private void StopAutoRefresh()
    {
        _autoRefreshCts?.Cancel();
        _autoRefreshCts?.Dispose();
        _autoRefreshCts = null;
    }

    private async Task AutoRefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            var connectedRefreshCount = 0;
            while (true)
            {
                await Task.Delay(AutoRefreshInterval, cancellationToken);
                if (!_telemetryHub.IsConnected)
                {
                    connectedRefreshCount = 0;
                    await TryConnectAsync();
                    await MainThread.InvokeOnMainThreadAsync(() => LoadTelemetryAsync(showRefreshIndicator: false));
                }
                else if (++connectedRefreshCount >= 6)
                {
                    connectedRefreshCount = 0;
                    await MainThread.InvokeOnMainThreadAsync(() => LoadTelemetryAsync(showRefreshIndicator: false));
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Dashboard is no longer visible.
        }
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
            SoilLabel.Text = $"{reading.SoilMoisture:F1}%";
            TemperatureLabel.Text = $"{reading.AirTemp:F1}°C";
            HumidityLabel.Text = $"{reading.AirHumidity:F1}%";
            StatusLabel.Text = $"Trực tiếp từ {reading.DeviceId} · {reading.Timestamp.ToLocalTime():t}";
        });
    }

    private async Task LoadTelemetryAsync(bool showRefreshIndicator = true)
    {
        if (!await _loadLock.WaitAsync(0)) return;
        if (showRefreshIndicator)
        {
            PageRefresh.IsRefreshing = true;
            StatusLabel.Text = "Đang tải dữ liệu cảm biến...";
        }

        try
        {
            var dashboard = await _farmerService.GetDashboardAsync();
            RenderParcels(dashboard);
            GardenLabel.Text = string.IsNullOrWhiteSpace(dashboard.Location)
                ? dashboard.GardenName
                : $"{dashboard.GardenName} · {dashboard.Location}";
            SoilLabel.Text = dashboard.SoilMoisture is null ? "--" : $"{dashboard.SoilMoisture:F1}%";
            TemperatureLabel.Text = dashboard.AirTemperature is null ? "--" : $"{dashboard.AirTemperature:F1}°C";
            HumidityLabel.Text = dashboard.AirHumidity is null ? "--" : $"{dashboard.AirHumidity:F1}%";
            AlertsLabel.Text = dashboard.UnacknowledgedAlertCount == 0
                ? "Không có cảnh báo chưa xử lý"
                : $"{dashboard.UnacknowledgedAlertCount} cảnh báo chưa xử lý";
            var onlineDevices = dashboard.Devices.Count(device =>
                string.Equals(device.Status, "Active", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(device.Status, "Online", StringComparison.OrdinalIgnoreCase));
            DevicesSummaryLabel.Text = $"{onlineDevices}/{dashboard.Devices.Count} thiết bị đang hoạt động";
            SystemHealthLabel.Text = $"{onlineDevices} / {dashboard.Devices.Count}";
            StatusLabel.Text = $"{dashboard.Location ?? "Chưa có vị trí"} · Cập nhật lúc {DateTime.Now:t}";
        }
        catch (HttpRequestException)
        {
            StatusLabel.Text = "Không thể kết nối IGMS API.";
        }
        catch (InvalidOperationException exception)
        {
            StatusLabel.Text = exception.Message;
        }
        finally
        {
            if (showRefreshIndicator) PageRefresh.IsRefreshing = false;
            _loadLock.Release();
        }
    }

    private void RenderParcels(FarmerDashboard dashboard)
    {
        ParcelsList.Children.Clear();
        var parcels = dashboard.Parcels ?? [];
        ParcelCountLabel.Text = $"{parcels.Count} lô";

        if (parcels.Count == 0)
        {
            ParcelsList.Children.Add(FarmerUi.Label("Chưa có phân khu canh tác nào trong vườn.", 13, FarmerUi.Muted));
            return;
        }

        foreach (var parcel in parcels)
        {
            var parcelDevices = dashboard.Devices.Where(device => device.ParcelId == parcel.Id).ToList();
            var totalCount = parcel.TotalDevices > 0 ? parcel.TotalDevices : parcelDevices.Count;
            var onlineCount = parcel.OnlineDevices > 0
                ? parcel.OnlineDevices
                : parcelDevices.Count(device => device.LastReadingAt.HasValue && (DateTime.UtcNow - device.LastReadingAt.Value.ToUniversalTime()).TotalMinutes < 15);
            var soilMoisture = parcel.AvgSoilMoisture ?? Average(parcelDevices.Select(device => device.SoilMoisture));
            var airTemperature = parcel.AvgAirTemp ?? Average(parcelDevices.Select(device => device.AirTemperature));
            var isIrrigating = parcel.IsIrrigating || parcelDevices.Any(device => device.IsIrrigating);

            var statusText = isIrrigating
                ? "Đang tưới"
                : soilMoisture is null ? "Chưa có dữ liệu" : soilMoisture < parcel.IrrigationThreshold ? "Cần tưới" : soilMoisture > 85 ? "Đất quá ẩm" : "Đạt chuẩn";
            var statusColor = isIrrigating ? Color.FromArgb("#1D4ED8")
                : soilMoisture is null ? FarmerUi.Muted
                : soilMoisture < parcel.IrrigationThreshold ? Color.FromArgb("#B91C1C")
                : soilMoisture > 85 ? Color.FromArgb("#A16207")
                : FarmerUi.Green;
            var statusBackground = isIrrigating ? Color.FromArgb("#EFF6FF")
                : soilMoisture is null ? Color.FromArgb("#F3F4F6")
                : soilMoisture < parcel.IrrigationThreshold ? Color.FromArgb("#FEF2F2")
                : soilMoisture > 85 ? Color.FromArgb("#FEFCE8")
                : Color.FromArgb("#ECFDF5");

            var nameLabel = FarmerUi.Label(parcel.Name, 15, FarmerUi.Text, FontAttributes.Bold);
            nameLabel.LineBreakMode = LineBreakMode.TailTruncation;
            var detailsButton = new Button
            {
                Text = "ⓘ  Chi tiết",
                FontSize = 12,
                FontAttributes = FontAttributes.Bold,
                TextColor = FarmerUi.Green,
                BorderColor = Color.FromArgb("#86C99A"),
                BorderWidth = 1,
                CornerRadius = 20,
                BackgroundColor = Colors.White,
                Padding = new Thickness(12, 7),
                HorizontalOptions = LayoutOptions.End
            };
            detailsButton.Clicked += async (_, _) => await ShowParcelDetailsAsync(parcel, onlineCount, totalCount, soilMoisture, airTemperature, isIrrigating);

            var subtitle = FarmerUi.Label($"{onlineCount}/{totalCount} trạm  ·  {FormatArea(parcel.AreaSquareMeters)}", 12, FarmerUi.Muted);
            var measurements = FarmerUi.Label(
                $"Ẩm đất: {FormatMetric(soilMoisture, "%")}   ·   Nhiệt độ: {FormatMetric(airTemperature, "°C")}",
                12, FarmerUi.Muted);
            var statusLabel = new Label
            {
                Text = statusText,
                FontSize = 11,
                FontAttributes = FontAttributes.Bold,
                TextColor = statusColor,
                VerticalTextAlignment = TextAlignment.Center
            };
            var status = new Border
            {
                StrokeThickness = 0,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 },
                BackgroundColor = statusBackground,
                Padding = new Thickness(10, 5),
                VerticalOptions = LayoutOptions.Center,
                Content = statusLabel
            };
            var actionsRow = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition(GridLength.Auto),
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Auto)
                },
                ColumnSpacing = 8,
                VerticalOptions = LayoutOptions.Center
            };
            actionsRow.Add(status, 0, 0);
            actionsRow.Add(detailsButton, 2, 0);

            var parcelCard = FarmerUi.Card(new VerticalStackLayout
            {
                Spacing = 8,
                Children =
                {
                    new HorizontalStackLayout { Spacing = 9, Children = { FarmerUi.Label("⌗", 21, FarmerUi.Green, FontAttributes.Bold), nameLabel } },
                    subtitle,
                    measurements,
                    actionsRow
                }
            }, Color.FromArgb("#E0ECE0"), 12);
            ParcelsList.Children.Add(parcelCard);
        }
    }

    private async Task ShowParcelDetailsAsync(FarmerParcelDetail parcel, int onlineCount, int totalCount, double? soilMoisture, double? airTemperature, bool isIrrigating)
    {
        var overview = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
            ColumnSpacing = 9,
            RowSpacing = 9
        };
        AddParcelDetail(overview, 0, 0, "Mã lô", parcel.Id.ToString());
        AddParcelDetail(overview, 0, 1, "Diện tích", FormatArea(parcel.AreaSquareMeters));
        AddParcelDetail(overview, 1, 0, "Số lượng cây", parcel.PlantCount?.ToString("N0") ?? "Chưa cập nhật");
        AddParcelDetail(overview, 1, 1, "Tình trạng", DisplayValue(parcel.CultivationStatus));
        AddParcelDetail(overview, 2, 0, "Trạm hoạt động", $"{onlineCount}/{totalCount}");
        AddParcelDetail(overview, 2, 1, "Trạng thái tưới", isIrrigating ? "Đang tưới" : "Không tưới");
        AddParcelDetail(overview, 3, 0, "Ngưỡng tưới", $"{parcel.IrrigationThreshold:N0}%");
        AddParcelDetail(overview, 3, 1, "Thổ nhưỡng", DisplayValue(parcel.SoilType));

        var sensors = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 9,
            Children =
            {
                ParcelMetric("Độ ẩm đất trung bình", FormatMetric(soilMoisture, "%"), "#ECFDF5"),
                ParcelMetric("Nhiệt độ trung bình", FormatMetric(airTemperature, "°C"), "#FFFBEB")
            }
        };
        sensors.SetColumn(sensors.Children[1], 1);

        var devices = parcel.DeviceCodes.Count == 0 ? "Chưa gán thiết bị" : string.Join(", ", parcel.DeviceCodes);
        var body = new VerticalStackLayout
        {
            Spacing = 12,
            Children =
            {
                FarmerUi.Label("TỔNG QUAN LÔ", 12, FarmerUi.Muted, FontAttributes.Bold),
                overview,
                FarmerUi.Label("ĐIỀU KIỆN VƯỜN", 12, FarmerUi.Muted, FontAttributes.Bold),
                sensors,
                FarmerUi.Card(new VerticalStackLayout
                {
                    Spacing = 5,
                    Children =
                    {
                        FarmerUi.Label("THIẾT BỊ", 10, FarmerUi.Muted, FontAttributes.Bold),
                        FarmerUi.Label(devices, 13, FarmerUi.Text),
                        FarmerUi.Label("GHI CHÚ", 10, FarmerUi.Muted, FontAttributes.Bold),
                        FarmerUi.Label(DisplayValue(parcel.Description), 13, FarmerUi.Text)
                    }
                }, Color.FromArgb("#E7EEE8"), 12)
            }
        };
        await WorkspaceDialogs.ShowCardAsync(this, $"Chi tiết lô · {parcel.Name}", body,
            [new WorkspaceDialogAction("Đóng", FarmerUi.GreenSoft, FarmerUi.GreenDark)]);
    }

    private static void AddParcelDetail(Grid grid, int row, int column, string title, string value)
    {
        var field = FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 4,
            Children =
            {
                FarmerUi.Label(title.ToUpperInvariant(), 9, FarmerUi.Muted, FontAttributes.Bold),
                FarmerUi.Label(value, 12, FarmerUi.Text, FontAttributes.Bold)
            }
        }, Color.FromArgb("#E7EEE8"), 10);
        grid.SetRow(field, row);
        grid.SetColumn(field, column);
        grid.Children.Add(field);
    }

    private static View ParcelMetric(string title, string value, string background)
    {
        var card = FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 4,
            Children =
            {
                FarmerUi.Label(title, 10, FarmerUi.Muted),
                FarmerUi.Label(value, 16, FarmerUi.Text, FontAttributes.Bold)
            }
        }, Color.FromArgb("#E7EEE8"), 11);
        card.BackgroundColor = Color.FromArgb(background);
        return card;
    }

    private static double? Average(IEnumerable<double?> values)
    {
        var presentValues = values.Where(value => value.HasValue).Select(value => value!.Value).ToList();
        return presentValues.Count == 0 ? null : presentValues.Average();
    }

    private static string FormatMetric(double? value, string unit) => value is null ? "--" : $"{value:0.0}{unit}";
    private static string FormatArea(double? area) => area is null ? "Quy mô chưa cập nhật" : $"{area:N0} m²";
    private static string DisplayValue(string? value) => string.IsNullOrWhiteSpace(value) ? "Chưa cập nhật" : value;
}


