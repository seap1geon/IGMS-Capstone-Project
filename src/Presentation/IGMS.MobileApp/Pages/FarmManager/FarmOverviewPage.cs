using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class FarmOverviewPage : ContentView
{
    private readonly ManagementService _management;
    private readonly RefreshView _refreshView;
    private readonly Label _statusLabel;

    private readonly Label _gardenCountLabel;
    private readonly Label _parcelCountLabel;
    private readonly Label _deviceCountLabel;
    private readonly Label _totalAreaLabel;

    private readonly Label _avgSoilLabel;
    private readonly Label _avgTempLabel;
    private readonly Label _avgHumidityLabel;

    private readonly VerticalStackLayout _recentTelemetryContainer;

    public FarmOverviewPage(ManagementService management)
    {
        _management = management;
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

        // 3. Telemetry summary banner
        _avgSoilLabel = MetricValueLabel("#1B5E20");
        _avgTempLabel = MetricValueLabel("#A86A0A");
        _avgHumidityLabel = MetricValueLabel("#007E9D");

        var telemetryGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star }
            },
            ColumnSpacing = 8,
            Margin = new Thickness(0, 0, 0, 16)
        };

        var soilCard = CreateTelemetryMiniCard("ĐỘ ẨM ĐẤT", _avgSoilLabel, "%");
        var tempCard = CreateTelemetryMiniCard("NHIỆT ĐỘ", _avgTempLabel, "°C");
        var humCard = CreateTelemetryMiniCard("ĐỘ ẨM KK", _avgHumidityLabel, "%");

        telemetryGrid.Children.Add(soilCard);
        telemetryGrid.Children.Add(tempCard);
        telemetryGrid.Children.Add(humCard);

        Grid.SetColumn(soilCard, 0);
        Grid.SetColumn(tempCard, 1);
        Grid.SetColumn(humCard, 2);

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
                new Label
                {
                    Text = "VI KHÍ HẬU TÁN RỪNG (TRUNG BÌNH HIỆN TẠI)",
                    FontSize = 11,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = Color.FromArgb("#2E7D32"),
                    CharacterSpacing = .8,
                    Margin = new Thickness(0, 0, 0, 6)
                },
                telemetryGrid,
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

    public async Task RefreshDataAsync() => await LoadDataAsync();

    private async Task LoadDataAsync()
    {
        _refreshView.IsRefreshing = true;
        _statusLabel.Text = "Đang đồng bộ số liệu nông trại…";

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

            // 2. Update Telemetry Averages
            if (telemetry.Count > 0)
            {
                var avgSoil = telemetry.Average(t => t.SoilMoisture);
                var avgTemp = telemetry.Average(t => t.AirTemp);
                var avgHum = telemetry.Average(t => t.AirHumidity);

                _avgSoilLabel.Text = $"{avgSoil:F1}%";
                _avgTempLabel.Text = $"{avgTemp:F1}°C";
                _avgHumidityLabel.Text = $"{avgHum:F1}%";
            }
            else
            {
                _avgSoilLabel.Text = "--";
                _avgTempLabel.Text = "--";
                _avgHumidityLabel.Text = "--";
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
            _refreshView.IsRefreshing = false;
        }
    }

    private static Label MetricValueLabel(string hexColor = "#1B5E20") => new()
    {
        Text = "—",
        FontSize = 22,
        FontAttributes = FontAttributes.Bold,
        TextColor = Color.FromArgb(hexColor)
    };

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

    private static Border CreateTelemetryMiniCard(string title, Label valueLabel, string unit)
    {
        return new Border
        {
            Stroke = Color.FromArgb("#E0ECE0"),
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            BackgroundColor = Colors.White,
            Padding = new Thickness(10, 10),
            Content = new VerticalStackLayout
            {
                Spacing = 3,
                HorizontalOptions = LayoutOptions.Center,
                Children =
                {
                    new Label
                    {
                        Text = title,
                        FontSize = 9,
                        FontAttributes = FontAttributes.Bold,
                        TextColor = Color.FromArgb("#66756B"),
                        HorizontalTextAlignment = TextAlignment.Center
                    },
                    valueLabel
                }
            }
        };
    }

    private static Border CreateTelemetryRowCard(TelemetryReading r)
    {
        return new Border
        {
            Stroke = Color.FromArgb("#E0ECE0"),
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            BackgroundColor = Colors.White,
            Padding = new Thickness(14, 10),
            Content = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = GridLength.Auto }
                },
                Children =
                {
                    new VerticalStackLayout
                    {
                        Spacing = 2,
                        Children =
                        {
                            new Label
                            {
                                Text = $"📡 {r.DeviceId}",
                                FontSize = 13,
                                FontAttributes = FontAttributes.Bold,
                                TextColor = Color.FromArgb("#1B5E20")
                            },
                            new Label
                            {
                                Text = $"Vườn #{r.GardenId} · {r.Timestamp.ToLocalTime():HH:mm:ss dd/MM}",
                                FontSize = 10,
                                TextColor = Color.FromArgb("#757575")
                            }
                        }
                    },
                    new HorizontalStackLayout
                    {
                        Spacing = 8,
                        VerticalOptions = LayoutOptions.Center,
                        Children =
                        {
                            new Label
                            {
                                Text = $"💧 {r.SoilMoisture:F1}%",
                                FontSize = 11,
                                FontAttributes = FontAttributes.Bold,
                                TextColor = Color.FromArgb("#1B5E20")
                            },
                            new Label
                            {
                                Text = $"🌡️ {r.AirTemp:F1}°C",
                                FontSize = 11,
                                FontAttributes = FontAttributes.Bold,
                                TextColor = Color.FromArgb("#A86A0A")
                            }
                        }
                    }
                }
            }
        };
    }
}
