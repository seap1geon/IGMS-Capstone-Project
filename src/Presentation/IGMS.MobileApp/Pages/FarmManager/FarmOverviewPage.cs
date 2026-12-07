using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class FarmOverviewPage : ContentView
{
    private readonly SemaphoreSlim _loadLock = new(1, 1);
    private readonly ManagementService _management;
    private readonly FarmManagerApi _api;
    private readonly RefreshView _refreshView;
    private readonly Label _statusLabel;

    private readonly Label _gardenCountLabel;
    private readonly Label _parcelCountLabel;
    private readonly Label _deviceCountLabel;
    private readonly Label _totalAreaLabel;

    private readonly VerticalStackLayout _statusPanel = new() { Spacing = 10 };
    private readonly VerticalStackLayout _recentTelemetryContainer;

    public FarmOverviewPage(ManagementService management, FarmManagerApi api)
    {
        _management = management;
        _api = api;
        BackgroundColor = Color.FromArgb("#F6F9F6");

        // 1. Header Banner
        var headerBanner = new Border
        {
            Stroke = Colors.Transparent,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            BackgroundColor = Color.FromArgb("#1B5E20"),
            Padding = new Thickness(18, 16),
            Margin = new Thickness(0, 0, 0, 14),
            Content = new VerticalStackLayout
            {
                Spacing = 6,
                Children =
                {
                    new HorizontalStackLayout
                    {
                        Spacing = 8,
                        Children =
                        {
                            new Border
                            {
                                Stroke = Colors.Transparent,
                                BackgroundColor = Color.FromArgb("#2E7D32"),
                                StrokeShape = new RoundRectangle { CornerRadius = 6 },
                                Padding = new Thickness(8, 3),
                                Content = new Label
                                {
                                    Text = "TRUNG TÂM ĐIỀU HÀNH",
                                    FontSize = 10,
                                    FontAttributes = FontAttributes.Bold,
                                    TextColor = Color.FromArgb("#C8E6C9"),
                                    CharacterSpacing = .8
                                }
                            },
                            new Border
                            {
                                Stroke = Colors.Transparent,
                                BackgroundColor = Color.FromArgb("#388E3C"),
                                StrokeShape = new RoundRectangle { CornerRadius = 6 },
                                Padding = new Thickness(8, 3),
                                Content = new Label
                                {
                                    Text = "PHẠM VI PHÂN CÔNG",
                                    FontSize = 10,
                                    FontAttributes = FontAttributes.Bold,
                                    TextColor = Colors.White,
                                    CharacterSpacing = .8
                                }
                            }
                        }
                    },
                    new Label
                    {
                        Text = "Xin chào, Quản Lý Vùng Trồng!",
                        FontSize = 18,
                        FontAttributes = FontAttributes.Bold,
                        TextColor = Colors.White
                    },
                    new Label
                    {
                        Text = "Tổng hợp toàn diện các vườn sâm, lô canh tác và vi khí hậu tán rừng.",
                        FontSize = 12,
                        TextColor = Color.FromArgb("#D8EAD9")
                    }
                }
            }
        };

        // Status label
        _statusLabel = new Label
        {
            Text = "Đang tải dữ liệu...",
            FontSize = 12,
            TextColor = Color.FromArgb("#66756B"),
            Margin = new Thickness(0, 0, 0, 10)
        };

        // 2. Bento Metrics
        _gardenCountLabel = MetricValueLabel();
        _parcelCountLabel = MetricValueLabel();
        _deviceCountLabel = MetricValueLabel();
        _totalAreaLabel = MetricValueLabel();

        var metricsGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star }
            },
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto }
            },
            ColumnSpacing = 10,
            RowSpacing = 10,
            Margin = new Thickness(0, 0, 0, 16)
        };

        var gardenCard = CreateBentoCard("🌿 VƯỜN SÂM", _gardenCountLabel, "Vùng trồng quản lý");
        var parcelCard = CreateBentoCard("🌱 LÔ CANH TÁC", _parcelCountLabel, "Phân khu canh tác");
        var deviceCard = CreateBentoCard("📡 THIẾT BỊ IOT", _deviceCountLabel, "Trạm đo & van tưới");
        var areaCard = CreateBentoCard("📐 TỔNG DIỆN TÍCH", _totalAreaLabel, "Quy mô canh tác");

        metricsGrid.Children.Add(gardenCard);
        metricsGrid.Children.Add(parcelCard);
        metricsGrid.Children.Add(deviceCard);
        metricsGrid.Children.Add(areaCard);

        Grid.SetRow(gardenCard, 0); Grid.SetColumn(gardenCard, 0);
        Grid.SetRow(parcelCard, 0); Grid.SetColumn(parcelCard, 1);
        Grid.SetRow(deviceCard, 1); Grid.SetColumn(deviceCard, 0);
        Grid.SetRow(areaCard, 1); Grid.SetColumn(areaCard, 1);

        // 3. 24-hour status summary
        _statusPanel.Margin = new Thickness(0, 0, 0, 16);
        RenderStatusPanel(null, null);

        // 4. Recent telemetry logs
        _recentTelemetryContainer = new VerticalStackLayout { Spacing = 10 };

        var mainContent = new VerticalStackLayout
        {
            Padding = new Thickness(16, 14, 16, 24),
            Spacing = 4,
            Children =
            {
                headerBanner,
                _statusLabel,
                new Label
                {
                    Text = "TÀI NGUYÊN VÀ KHÔNG GIAN CANH TÁC",
                    FontSize = 11,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = Color.FromArgb("#2E7D32"),
                    CharacterSpacing = .8,
                    Margin = new Thickness(0, 0, 0, 6)
                },
                metricsGrid,
                _statusPanel,
                new Label
                {
                    Text = "GÓI TIN CẢM BIẾN MỚI NHẤT TỪ VƯỜN",
                    FontSize = 11,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = Color.FromArgb("#2E7D32"),
                    CharacterSpacing = .8,
                    Margin = new Thickness(0, 4, 0, 6)
                },
                _recentTelemetryContainer
            }
        };

        _refreshView = new RefreshView
        {
            RefreshColor = Color.FromArgb("#2E7D32"),
            Content = new ScrollView { Content = mainContent }
        };
        _refreshView.Refreshing += async (_, _) => await LoadDataAsync();

        Content = _refreshView;
    }

    public async Task RefreshDataAsync(bool showRefreshIndicator = true) => await LoadDataAsync(showRefreshIndicator);

    private async Task LoadDataAsync(bool showRefreshIndicator = true)
    {
        if (!await _loadLock.WaitAsync(0))
        {
            if (showRefreshIndicator) _refreshView.IsRefreshing = false;
            return;
        }
        if (showRefreshIndicator)
        {
            _refreshView.IsRefreshing = true;
            _statusLabel.Text = "Đang đồng bộ số liệu nông trại…";
        }

        try
        {
            var gardensTask = _management.GetGardensAsync();
            var parcelsTask = _management.GetParcelsAsync();
            var devicesTask = _management.GetDevicesAsync();
            var telemetryTask = _management.GetLatestTelemetryAsync();

            await Task.WhenAll(gardensTask, parcelsTask, devicesTask, telemetryTask);

            var gardens = await gardensTask;
            var parcels = await parcelsTask;
            var devices = await devicesTask;
            var telemetry = await telemetryTask;

            // 1. Update Metrics
            _gardenCountLabel.Text = gardens.Count.ToString();
            _parcelCountLabel.Text = parcels.Count.ToString();
            _deviceCountLabel.Text = devices.Count.ToString();

            var totalArea = parcels.Sum(p => p.AreaSquareMeters ?? 0);
            _totalAreaLabel.Text = totalArea > 0 ? $"{totalArea:N0} m²" : "0 m²";

            // 2. Render the same 24-hour summary and live totals used by the WebAdmin overview.
            try
            {
                var to = DateTime.UtcNow;
                var from = to.AddHours(-24);
                var summaryTask = _api.GetReportSummaryAsync(from, to, null, null);
                var monitoringTask = _api.GetMonitoringOverviewAsync();
                await Task.WhenAll(summaryTask, monitoringTask);
                RenderStatusPanel(await summaryTask, await monitoringTask);
            }
            catch
            {
                RenderStatusPanel(null, null);
            }

            // 3. Render Latest Telemetry Cards
            _recentTelemetryContainer.Children.Clear();
            if (telemetry.Count == 0)
            {
                _recentTelemetryContainer.Children.Add(new Border
                {
                    Stroke = Color.FromArgb("#E0ECE0"),
                    StrokeShape = new RoundRectangle { CornerRadius = 12 },
                    BackgroundColor = Colors.White,
                    Padding = 14,
                    Content = new Label
                    {
                        Text = "Chưa nhận được gói tin vi khí hậu nào từ các trạm IoT.",
                        FontSize = 12,
                        TextColor = Color.FromArgb("#66756B"),
                        HorizontalTextAlignment = TextAlignment.Center
                    }
                });
            }
            else
            {
                foreach (var t in telemetry.Take(5))
                {
                    _recentTelemetryContainer.Children.Add(CreateTelemetryRowCard(t));
                }
            }

            _statusLabel.Text = $"Cập nhật lúc {DateTime.Now:HH:mm:ss} · {gardens.Count} vườn sâm · {parcels.Count} lô sâm";
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Lỗi cập nhật: {ex.Message}";
        }
        finally
        {
            if (showRefreshIndicator) _refreshView.IsRefreshing = false;
            _loadLock.Release();
        }
    }

    private static Label MetricValueLabel(string hexColor = "#1B5E20") => new()
    {
        Text = "—",
        FontSize = 22,
        FontAttributes = FontAttributes.Bold,
        TextColor = Color.FromArgb(hexColor)
    };

    private void RenderStatusPanel(ReportSummaryModel? summary, ManagerMonitoringTotalsModel? totals)
    {
        _statusPanel.Children.Clear();
        _statusPanel.Children.Add(new Label
        {
            Text = "TÌNH TRẠNG 24 GIỜ QUA",
            FontSize = 11,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#2E7D32"),
            CharacterSpacing = .8,
            Margin = new Thickness(0, 0, 0, 2)
        });

        if (summary is null || totals is null)
        {
            _statusPanel.Children.Add(new Border
            {
                Stroke = Color.FromArgb("#E0ECE0"),
                StrokeShape = new RoundRectangle { CornerRadius = 12 },
                BackgroundColor = Colors.White,
                Padding = 14,
                Content = new Label { Text = "Chưa tải được tình trạng giám sát.", FontSize = 12, TextColor = Color.FromArgb("#66756B") }
            });
            return;
        }

        var climateTone = summary.TelemetryCount == 0 ? "#64748B"
            : summary.OptimalClimatePercentage >= 70 ? "#059669"
            : summary.OptimalClimatePercentage >= 40 ? "#D97706" : "#DC2626";
        var climateChip = summary.TelemetryCount == 0 ? "Chưa có DL"
            : summary.OptimalClimatePercentage >= 70 ? "Rất tốt"
            : summary.OptimalClimatePercentage >= 40 ? "Cần theo dõi" : "Cần chú ý";
        var outOfRangeTone = totals.ParcelsCritical > 0 ? "#DC2626"
            : totals.ParcelsOutOfRange > 0 ? "#D97706" : "#059669";
        var outOfRangeChip = totals.ParcelsCritical > 0 ? $"{totals.ParcelsCritical} nguy cấp"
            : totals.ParcelsOutOfRange > 0 ? "Cần theo dõi" : "Trong ngưỡng";
        var alertTone = totals.CriticalOpenAlertCount > 0 || totals.DiseasedParcelCount > 0 ? "#DC2626"
            : totals.OpenAlertCount > 0 ? "#D97706" : "#059669";
        var diseaseChip = totals.DiseasedParcelCount > 0 ? $"{totals.DiseasedParcelCount} lô có bệnh" : "Không có bệnh hại";

        var cards = new View[]
        {
            CreateStatusCard("VI KHÍ HẬU ĐẠT CHUẨN", "🛡", Percent(summary.OptimalClimatePercentage), "%", climateChip, climateTone,
                "Thời gian đạt 15–25°C và ẩm đất 60–75%",
                CreateProgressBar(summary.TelemetryCount > 0 ? summary.OptimalClimatePercentage ?? 0 : 0, climateTone),
                "Mục tiêu ≥ 70%", $"{summary.TelemetryCount:N0} bản ghi"),
            CreateStatusCard("LÔ NGOÀI NGƯỠNG", "🌡", totals.ParcelsOutOfRange.ToString(), $"/ {totals.ParcelCount} lô", outOfRangeChip, outOfRangeTone,
                "Có chỉ số vượt hồ sơ ngưỡng của lô",
                CreateSplitBar((totals.ParcelsCritical, "#DC2626"), (Math.Max(0, totals.ParcelsOutOfRange - totals.ParcelsCritical), "#D97706"), (Math.Max(0, totals.ParcelCount - totals.ParcelsOutOfRange), "#059669")),
                OutOfRangeReasons(totals), $"{Math.Max(0, totals.ParcelCount - totals.ParcelsOutOfRange)} lô trong ngưỡng"),
            CreateStatusCard("THIẾT BỊ & TƯỚI", "📶", totals.OnlineCount.ToString(), $"/ {totals.DeviceCount} trực tuyến", $"{totals.IrrigatingCount} đang tưới", "#0284C7",
                "Trực tuyến: có dữ liệu trong 15 phút gần nhất",
                CreateProgressBar(totals.DeviceCount > 0 ? totals.OnlineCount * 100d / totals.DeviceCount : 0, "#0284C7"),
                totals.OfflineCount > 0 ? $"{totals.OfflineCount} mất kết nối" : "Tất cả đang kết nối",
                $"24 giờ: {summary.TotalIrrigationCount} lượt tưới ({summary.AutoIrrigationCount} tự động · {summary.ManualIrrigationCount} thủ công)"),
            CreateStatusCard("CẢNH BÁO & BỆNH HẠI", "⚠️", totals.OpenAlertCount.ToString(), "chưa xử lý", diseaseChip, alertTone,
                "Cảnh báo thiết bị và sổ theo dõi bệnh hại",
                CreateSplitBar((Math.Max(0, summary.AlertCount - summary.AcknowledgedAlertCount), "#DC2626"), (summary.AcknowledgedAlertCount, "#059669")),
                $"Đã xử lý {summary.AcknowledgedAlertCount}/{summary.AlertCount} trong 24 giờ",
                totals.HeldParcelCount > 0 ? $"{totals.HeldParcelCount} lô đang khóa tưới" : "Không lô nào khóa tưới")
        };

        var grid = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
            ColumnSpacing = 9,
            RowSpacing = 9
        };
        for (var i = 0; i < cards.Length; i++)
        {
            grid.Add(cards[i], i % 2, i / 2);
        }
        _statusPanel.Children.Add(grid);
    }

    private static Border CreateStatusCard(string title, string icon, string value, string unit, string chip, string tone,
        string description, View bar, string leftFooter, string rightFooter)
    {
        var badge = new Border
        {
            Stroke = Colors.Transparent,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            BackgroundColor = Color.FromArgb("#F8FAFC"),
            Padding = new Thickness(7, 4),
            Content = new Label { Text = chip, FontSize = 9, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb(tone), LineBreakMode = LineBreakMode.TailTruncation }
        };
        var heading = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 4
        };
        heading.Add(new Label { Text = title, FontSize = 9, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#64748B"), LineBreakMode = LineBreakMode.TailTruncation }, 0, 0);
        heading.Add(new Label { Text = icon, FontSize = 13, HorizontalTextAlignment = TextAlignment.Center }, 1, 0);
        var valueRow = new HorizontalStackLayout
        {
            Spacing = 3,
            Children =
            {
                new Label { Text = value, FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#0F172A"), VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation },
                new Label { Text = unit, FontSize = 10, TextColor = Color.FromArgb("#64748B"), VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation }
            }
        };
        var footer = new VerticalStackLayout
        {
            Spacing = 2,
            Children =
            {
                new Label { Text = leftFooter, FontSize = 9, TextColor = Color.FromArgb("#64748B"), LineBreakMode = LineBreakMode.WordWrap },
                new Label { Text = rightFooter, FontSize = 9, TextColor = Color.FromArgb("#64748B"), LineBreakMode = LineBreakMode.WordWrap }
            }
        };
        return new Border
        {
            Stroke = Color.FromArgb("#E2E8F0"),
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            BackgroundColor = Colors.White,
            Padding = new Thickness(11, 10),
            Content = new VerticalStackLayout
            {
                Spacing = 7,
                Children =
                {
                    heading,
                    valueRow,
                    badge,
                    new Label { Text = description, FontSize = 10, TextColor = Color.FromArgb("#64748B"), LineBreakMode = LineBreakMode.WordWrap, HeightRequest = 30, VerticalTextAlignment = TextAlignment.Start },
                    bar,
                    footer
                }
            }
        };
    }

    private static View CreateProgressBar(double percentage, string color)
    {
        var ratio = Math.Clamp(percentage, 0, 100) / 100d;
        var grid = new Grid
        {
            HeightRequest = 6,
            ColumnDefinitions =
            {
                new ColumnDefinition(new GridLength(Math.Max(ratio, .0001), GridUnitType.Star)),
                new ColumnDefinition(new GridLength(Math.Max(1 - ratio, .0001), GridUnitType.Star))
            }
        };
        grid.Add(new BoxView { Color = Color.FromArgb(color), CornerRadius = 3 }, 0, 0);
        grid.Add(new BoxView { Color = Color.FromArgb("#EEF2F4"), CornerRadius = 3 }, 1, 0);
        return grid;
    }

    private static View CreateSplitBar(params (int Count, string Color)[] segments)
    {
        var total = segments.Sum(segment => Math.Max(0, segment.Count));
        var grid = new Grid { HeightRequest = 6 };
        if (total == 0)
        {
            grid.Children.Add(new BoxView { Color = Color.FromArgb("#EEF2F4"), CornerRadius = 3 });
            return grid;
        }
        foreach (var segment in segments)
            grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(Math.Max(segment.Count, .0001), GridUnitType.Star)));
        for (var i = 0; i < segments.Length; i++)
            grid.Add(new BoxView { Color = Color.FromArgb(segments[i].Color) }, i, 0);
        return grid;
    }

    private static string Percent(double? value) => value.HasValue ? value.Value.ToString("0.#") : "--";

    private static string OutOfRangeReasons(ManagerMonitoringTotalsModel totals)
    {
        var reasons = new List<string>();
        if (totals.DryParcels > 0) reasons.Add($"{totals.DryParcels} đất khô");
        if (totals.HotParcels > 0) reasons.Add($"{totals.HotParcels} nhiệt độ");
        if (totals.HumidityParcels > 0) reasons.Add($"{totals.HumidityParcels} ẩm không khí");
        return reasons.Count > 0 ? string.Join(" · ", reasons) : "Không có lô vượt ngưỡng";
    }

    private static Border CreateBentoCard(string title, Label valueLabel, string subtitle)
    {
        return new Border
        {
            Stroke = Color.FromArgb("#E0ECE0"),
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            BackgroundColor = Colors.White,
            Padding = new Thickness(14, 12),
            Content = new VerticalStackLayout
            {
                Spacing = 4,
                Children =
                {
                    new Label
                    {
                        Text = title,
                        FontSize = 10,
                        FontAttributes = FontAttributes.Bold,
                        TextColor = Color.FromArgb("#66756B"),
                        CharacterSpacing = .6
                    },
                    valueLabel,
                    new Label
                    {
                        Text = subtitle,
                        FontSize = 11,
                        TextColor = Color.FromArgb("#757575")
                    }
                }
            }
        };
    }

    private static Border CreateTelemetryRowCard(TelemetryReading r)
    {
        var device = new VerticalStackLayout
        {
            Spacing = 2,
            Children =
            {
                new Label
                {
                    Text = $"📡 {r.DeviceId}",
                    FontSize = 13,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = Color.FromArgb("#1B5E20"),
                    LineBreakMode = LineBreakMode.TailTruncation
                },
                new Label
                {
                    Text = $"Vườn #{r.GardenId} · {r.Timestamp.ToLocalTime():HH:mm:ss dd/MM}",
                    FontSize = 10,
                    TextColor = Color.FromArgb("#757575")
                }
            }
        };
        var readings = new HorizontalStackLayout
        {
            Spacing = 8,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = $"💧 {r.SoilMoisture:F1}%", FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20") },
                new Label { Text = $"🌡️ {r.AirTemp:F1}°C", FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#A86A0A") }
            }
        };
        var content = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 12,
            Children = { device, readings }
        };
        Grid.SetColumn(readings, 1);
        return new Border
        {
            Stroke = Color.FromArgb("#E0ECE0"),
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            BackgroundColor = Colors.White,
            Padding = new Thickness(14, 10),
            Content = content
        };
    }
}
