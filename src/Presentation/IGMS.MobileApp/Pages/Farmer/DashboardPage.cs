using IGMS.MobileApp.Services;
using Microsoft.Maui.Layouts;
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
    private readonly Button DiseaseRegisterButton;

    public DashboardPage(FarmerService farmerService, TelemetryHubService telemetryHub)
    {
        _farmerService = farmerService;
        _telemetryHub = telemetryHub;
        BackgroundColor = FarmerUi.Surface;

        GardenLabel = new Label { FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = Colors.White };
        StatusLabel = FarmerUi.Label("Đang kết nối luồng cảm biến...", 12, FarmerUi.Muted);
        SoilLabel = FarmerUi.Label("--", 27, FarmerUi.GreenDark, FontAttributes.Bold);
        TemperatureLabel = FarmerUi.Label("--", 27, Color.FromArgb("#A86A0A"), FontAttributes.Bold);
        HumidityLabel = FarmerUi.Label("--", 27, Color.FromArgb("#007E9D"), FontAttributes.Bold);
        SystemHealthLabel = FarmerUi.Label("-- / --", 25, Color.FromArgb("#4F46E5"), FontAttributes.Bold);
        AlertsLabel = FarmerUi.Label("Đang tải cảnh báo...", 14, Color.FromArgb("#62420B"));
        DevicesSummaryLabel = FarmerUi.Label("Đang tải thiết bị...", 18, FarmerUi.GreenDark, FontAttributes.Bold);
        ParcelCountLabel = FarmerUi.Label("0 lô", 12, FarmerUi.GreenDark, FontAttributes.Bold);
        ParcelsList = new VerticalStackLayout { Spacing = 10 };
        DiseaseRegisterButton = new Button
        {
            Text = "🦠  Sổ bệnh hại",
            FontSize = 14,
            FontAttributes = FontAttributes.Bold,
            TextColor = FarmerUi.GreenDark,
            BackgroundColor = FarmerUi.GreenSoft,
            CornerRadius = 14,
            HorizontalOptions = LayoutOptions.Fill
        };
        DiseaseRegisterButton.Clicked += async (_, _) => await WorkspaceDialogs.PushPageAsync(new FarmerDiseasesPage(_farmerService));

        var greeting = FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 4,
            Children =
            {
                FarmerUi.Label("☀️  TỔNG QUAN NHÀ NÔNG", 12, Color.FromArgb("#C8E6C9"), FontAttributes.Bold),
                GardenLabel,
                FarmerUi.Label("Theo dõi vi khí hậu và tình trạng thiết bị tại vườn của bạn.", 14, Colors.White)
            }
        }, FarmerUi.GreenDark, 18);
        greeting.BackgroundColor = FarmerUi.GreenDark;

        var updateInfo = new VerticalStackLayout
        {
            Spacing = 3,
            Margin = new Thickness(4, -5, 4, 0),
            Children =
            {
                StatusLabel,
                FarmerUi.Label("⟳  Cập nhật mỗi 5 giây", 10, FarmerUi.Green)
            }
        };

        var metrics = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
            ColumnSpacing = 12,
            RowSpacing = 12
        };
        AddDashboardMetric(metrics, 0, 0, "💧 ĐỘ ẨM ĐẤT TB", SoilLabel, "Độ ẩm đất", "#A9D8B3", "#2E7D32");
        AddDashboardMetric(metrics, 0, 1, "🌡️ NHIỆT ĐỘ TB", TemperatureLabel, "Nhiệt độ không khí", "#F0D59C", "#A86A0A");
        AddDashboardMetric(metrics, 1, 0, "💧 ĐỘ ẨM KHÍ TB", HumidityLabel, "Độ ẩm không khí", "#9BDDEB", "#007E9D");
        var healthCard = FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 5,
            Children =
            {
                FarmerUi.Label("📡 SỨC KHỎE HỆ THỐNG", 11, FarmerUi.Muted, FontAttributes.Bold),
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
                FarmerUi.Label("⚠️ CẦN CHÚ Ý", 11, Color.FromArgb("#8A5700"), FontAttributes.Bold),
                AlertsLabel
            }
        }, Color.FromArgb("#F0D59C"), 15);
        alertsCard.BackgroundColor = Color.FromArgb("#FFF8E9");

        var devicesCard = FarmerUi.Card(new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                FarmerUi.Label("📡 THIẾT BỊ HOẠT ĐỘNG", 11, FarmerUi.Muted, FontAttributes.Bold),
                DevicesSummaryLabel,
                FarmerUi.Label("Mở tab Thiết bị để xem danh sách và điều khiển thiết bị.", 13, FarmerUi.Muted)
            }
        }, padding: 12);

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
        var parcelHeaderIcon = FarmerUi.Label("🌱", 20, FarmerUi.Green, FontAttributes.Bold);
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
        }, padding: 12);

        var body = new VerticalStackLayout
        {
            Padding = new Thickness(20, 18, 20, 28),
            Spacing = 16,
            Children = { greeting, updateInfo, metrics, DiseaseRegisterButton, parcelsCard, alertsCard, devicesCard }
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
            DiseaseRegisterButton.Text = dashboard.TreatingDiseaseCount > 0
                ? $"🦠  Sổ bệnh hại  ·  {dashboard.TreatingDiseaseCount} đang điều trị"
                : "🦠  Sổ bệnh hại";
            GardenLabel.Text = string.IsNullOrWhiteSpace(dashboard.Location)
                ? dashboard.GardenName
                : $"{dashboard.GardenName} · {dashboard.Location}";
            SoilLabel.Text = dashboard.SoilMoisture is null ? "--" : $"{dashboard.SoilMoisture:F1}%";
            TemperatureLabel.Text = dashboard.AirTemperature is null ? "--" : $"{dashboard.AirTemperature:F1}°C";
            HumidityLabel.Text = dashboard.AirHumidity is null ? "--" : $"{dashboard.AirHumidity:F1}%";
            AlertsLabel.Text = dashboard.UnacknowledgedAlertCount == 0
                ? "Không có cảnh báo chưa xử lý"
                : $"{dashboard.UnacknowledgedAlertCount} cảnh báo chưa xử lý";
            var onlineDevices = dashboard.Devices.Count(device => device.IsOnline);
            DevicesSummaryLabel.Text = $"{onlineDevices}/{dashboard.Devices.Count} thiết bị trực tuyến";
            SystemHealthLabel.Text = $"{onlineDevices} / {dashboard.Devices.Count}";
            StatusLabel.Text = $"Cập nhật lúc {DateTime.Now:t}";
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
            ParcelsList.Children.Add(FarmerUi.Label("Bạn chưa được phân công quản lý lô nào trong vườn. Vui lòng liên hệ Quản lý vườn để được giao lô.", 13, FarmerUi.Muted));
            return;
        }

        foreach (var parcel in parcels)
        {
            var parcelDevices = dashboard.Devices.Where(device => device.ParcelId == parcel.Id).ToList();
            var totalCount = parcel.TotalDevices > 0 ? parcel.TotalDevices : parcelDevices.Count;
            var onlineCount = parcel.OnlineDevices > 0
                ? parcel.OnlineDevices
                : parcelDevices.Count(device => device.LastReadingAt.HasValue && (DateTime.UtcNow - TelemetryTimestamp.AsUtc(device.LastReadingAt.Value)).TotalMinutes < 15);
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
                $"💧 Ẩm đất: {FormatMetric(soilMoisture, "%")}   ·   🌡️ Nhiệt độ: {FormatMetric(airTemperature, "°C")}",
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

            var diseaseChips = new FlexLayout { Wrap = FlexWrap.Wrap, Direction = FlexDirection.Row, JustifyContent = FlexJustify.Start };
            foreach (var disease in parcel.ActiveDiseases ?? [])
                diseaseChips.Children.Add(ParcelChip($"Bệnh: {disease}", "#FEE2E2", "#B91C1C"));
            if (parcel.HasDiseaseLock)
                diseaseChips.Children.Add(ParcelChip("Khóa tưới", "#FEF3C7", "#92400E"));

            var parcelCard = FarmerUi.Card(new VerticalStackLayout
            {
                Spacing = 8,
                Children =
                {
                    new HorizontalStackLayout { Spacing = 9, Children = { FarmerUi.Label("🌿", 19, FarmerUi.Green, FontAttributes.Bold), nameLabel } },
                    subtitle,
                    diseaseChips,
                    measurements,
                    actionsRow
                }
            }, Color.FromArgb("#E0ECE0"), 12);
            ParcelsList.Children.Add(parcelCard);
        }
    }

    private static View ParcelChip(string text, string background, string foreground) => new Border
    {
        StrokeThickness = 0,
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
        BackgroundColor = Color.FromArgb(background),
        Padding = new Thickness(9, 4),
        Margin = new Thickness(0, 0, 6, 0),
        Content = new Label { Text = text, FontSize = 10, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb(foreground) }
    };

    private async Task ShowParcelDetailsAsync(FarmerParcelDetail parcel, int onlineCount, int totalCount, double? soilMoisture, double? airTemperature, bool isIrrigating)
    {
        await WorkspaceDialogs.PushPageAsync(new FarmerPlotDetailsPage(_farmerService, parcel, onlineCount, totalCount, soilMoisture, airTemperature, isIrrigating));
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


