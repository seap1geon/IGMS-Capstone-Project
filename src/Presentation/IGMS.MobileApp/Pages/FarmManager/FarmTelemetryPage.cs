using System.Collections.Concurrent;
using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class FarmTelemetryPage : WorkspaceTabView
{
    private static readonly TimeSpan AutoRefreshInterval = TimeSpan.FromSeconds(5);
    private readonly ManagementService _management;
    private readonly TelemetryHubService _telemetryHub;
    private readonly RefreshView _refreshView;
    private readonly VerticalStackLayout _listContainer;
    private readonly Label _lastUpdatedLabel;
    private readonly SemaphoreSlim _loadLock = new(1, 1);
    private readonly ConcurrentDictionary<int, byte> _gardenIds = new();
    private CancellationTokenSource? _autoRefreshCts;
    private View? _emptyState;
    private bool _isVisible;

    public FarmTelemetryPage(ManagementService management, TelemetryHubService telemetryHub)
    {
        _management = management;
        _telemetryHub = telemetryHub;
        BackgroundColor = Color.FromArgb("#F6F9F6");

        var header = new VerticalStackLayout
        {
            Padding = new Thickness(20, 16, 20, 6),
            Spacing = 2,
            Children =
            {
                new Label
                {
                    Text = "Giám Sát Vi Khí Hậu Sâm",
                    FontSize = 22,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = Color.FromArgb("#1B5E20")
                },
                new Label
                {
                    Text = "Độ ẩm đất mùn & tiểu khí hậu tán rừng sâm Ngọc Linh",
                    FontSize = 12,
                    TextColor = Color.FromArgb("#556B58")
                }
            }
        };

        _lastUpdatedLabel = new Label
        {
            Text = "Cập nhật gần nhất: Đang tải...",
            FontSize = 11,
            TextColor = Color.FromArgb("#4E6B4F"),
            Margin = new Thickness(20, 0, 20, 12)
        };

        _listContainer = new VerticalStackLayout { Spacing = 14, Padding = new Thickness(20, 0, 20, 24) };

        _refreshView = new RefreshView
        {
            RefreshColor = Color.FromArgb("#2E7D32"),
            Content = new ScrollView
            {
                Content = new VerticalStackLayout
                {
                    Children = { header, _lastUpdatedLabel, _listContainer }
                }
            }
        };
        _refreshView.Refreshing += async (_, _) => await LoadDataAsync();

        Content = _refreshView;
    }

    public async Task RefreshDataAsync()
    {
        await LoadDataAsync();
    }

    public override async Task OnTabSelectedAsync()
    {
        await LoadDataAsync();
        StartAutoRefresh();
    }

    public override void OnTabDeselected() => StopAutoRefresh();

    public void StartAutoRefresh()
    {
        if (_autoRefreshCts is not null)
            return;

        _isVisible = true;
        _telemetryHub.ReadingReceived += OnReadingReceived;
        _autoRefreshCts = new CancellationTokenSource();
        _ = AutoRefreshAsync(_autoRefreshCts.Token);
        _ = TryConnectAsync();
    }

    public void StopAutoRefresh()
    {
        _isVisible = false;
        _telemetryHub.ReadingReceived -= OnReadingReceived;
        _autoRefreshCts?.Cancel();
        _autoRefreshCts?.Dispose();
        _autoRefreshCts = null;
        _ = StopHubAsync();
    }

    private async Task AutoRefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                await Task.Delay(AutoRefreshInterval, cancellationToken);
                if (!_telemetryHub.IsConnected)
                {
                    await TryConnectAsync();
                    await MainThread.InvokeOnMainThreadAsync(() => LoadDataAsync(showRefreshIndicator: false));
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The telemetry tab is no longer visible.
        }
    }

    private async Task LoadDataAsync(bool showRefreshIndicator = true)
    {
        if (!await _loadLock.WaitAsync(0))
            return;

        if (showRefreshIndicator)
            _refreshView.IsRefreshing = true;
        try
        {
            var readings = await _management.GetLatestTelemetryAsync();
            _listContainer.Children.Clear();
            _emptyState = null;
            _lastUpdatedLabel.Text = $"Cập nhật gần nhất: {DateTime.Now:HH:mm:ss · dd/MM/yyyy}";

            if (readings.Count == 0)
            {
                _emptyState = new Border
                {
                    Stroke = Color.FromArgb("#E0E0E0"),
                    StrokeShape = new RoundRectangle { CornerRadius = 14 },
                    BackgroundColor = Colors.White,
                    Padding = 24,
                    Content = new Label
                    {
                        Text = "Hiện chưa có gói tin cảm biến nào từ mạng lưới vườn.",
                        HorizontalOptions = LayoutOptions.Center,
                        TextColor = Colors.Gray
                    }
                };
                _listContainer.Children.Add(_emptyState);
                return;
            }

            foreach (var r in readings)
            {
                _listContainer.Children.Add(CreateTelemetryCard(r));
            }
        }
        catch (Exception ex)
        {
            _listContainer.Children.Clear();
            _listContainer.Children.Add(new Label
            {
                Text = $"Lỗi đọc chỉ số vi khí hậu: {ex.Message}",
                TextColor = Color.FromArgb("#C62828"),
                Padding = 20
            });
        }
        finally
        {
            if (showRefreshIndicator)
                _refreshView.IsRefreshing = false;
            _loadLock.Release();
        }
    }

    private async Task TryConnectAsync()
    {
        if (!_isVisible || _telemetryHub.IsConnected)
            return;

        try
        {
            var gardens = await _management.GetGardensAsync();
            _gardenIds.Clear();
            foreach (var garden in gardens)
                _gardenIds.TryAdd(garden.Id, 0);

            await _telemetryHub.StartAsync(_gardenIds.Keys);
        }
        catch (Exception)
        {
            // The existing API refresh remains the fallback while SignalR is unavailable.
        }
    }

    private async Task StopHubAsync()
    {
        try
        {
            await _telemetryHub.StopAsync();
        }
        catch (Exception)
        {
            // The page is hidden; the next selection will attempt a fresh connection.
        }
    }

    private void OnReadingReceived(TelemetryReading reading)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (!_isVisible || !_gardenIds.ContainsKey(reading.GardenId))
                return;

            if (_emptyState is not null)
            {
                _listContainer.Children.Remove(_emptyState);
                _emptyState = null;
            }
            else if (_listContainer.Children.Count == 1 && _listContainer.Children[0] is Label)
            {
                _listContainer.Children.Clear();
            }

            _listContainer.Children.Insert(0, CreateTelemetryCard(reading));
            while (_listContainer.Children.Count > 10)
                _listContainer.Children.RemoveAt(_listContainer.Children.Count - 1);

            _lastUpdatedLabel.Text = $"Trực tiếp · {reading.Timestamp.ToLocalTime():HH:mm:ss · dd/MM/yyyy}";
        });
    }

    private static Border CreateTelemetryCard(TelemetryReading r)
    {
        var isSoilOk = r.SoilMoisture >= 65 && r.SoilMoisture <= 80;
        var isTempOk = r.AirTemp >= 15 && r.AirTemp <= 25;
        var isHumidOk = r.AirHumidity >= 70 && r.AirHumidity <= 90;

        var statusBg = (isSoilOk && isTempOk && isHumidOk) ? Color.FromArgb("#E8F5E9") : Color.FromArgb("#FFF3E0");
        var statusColor = (isSoilOk && isTempOk && isHumidOk) ? Color.FromArgb("#2E7D32") : Color.FromArgb("#E65100");
        var statusText = (isSoilOk && isTempOk && isHumidOk) ? "● Tiểu khí hậu lý tưởng" : "▲ Cần chú ý điều chỉnh";

        return new Border
        {
            Stroke = Color.FromArgb("#D0E7D2"),
            StrokeThickness = 1.2,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            BackgroundColor = Colors.White,
            Padding = new Thickness(16, 14),
            Content = new VerticalStackLayout
            {
                Spacing = 10,
                Children =
                {
                    new Grid
                    {
                        ColumnDefinitions =
                        {
                            new ColumnDefinition { Width = GridLength.Star },
                            new ColumnDefinition { Width = GridLength.Auto }
                        },
                        Children =
                        {
                            new Label
                            {
                                Text = r.DeviceId,
                                FontSize = 16,
                                FontAttributes = FontAttributes.Bold,
                                TextColor = Color.FromArgb("#1B5E20")
                            },
                            new Border
                            {
                                Stroke = Colors.Transparent,
                                BackgroundColor = statusBg,
                                StrokeShape = new RoundRectangle { CornerRadius = 8 },
                                Padding = new Thickness(8, 4),
                                HorizontalOptions = LayoutOptions.End,
                                Content = new Label
                                {
                                    Text = statusText,
                                    FontSize = 11,
                                    FontAttributes = FontAttributes.Bold,
                                    TextColor = statusColor
                                }
                            }
                        }
                    },
                    new BoxView { HeightRequest = 1, Color = Color.FromArgb("#F0F4F0") },
                    new Grid
                    {
                        ColumnDefinitions =
                        {
                            new ColumnDefinition { Width = GridLength.Star },
                            new ColumnDefinition { Width = GridLength.Star },
                            new ColumnDefinition { Width = GridLength.Star },
                            new ColumnDefinition { Width = GridLength.Star }
                        },
                        Children =
                        {
                            CreateMetricColumn("💧 Ẩm đất", $"{r.SoilMoisture:F1}%", isSoilOk ? Color.FromArgb("#2E7D32") : Color.FromArgb("#C62828"), 0),
                            CreateMetricColumn("🌡️ Nhiệt độ", $"{r.AirTemp:F1}°C", isTempOk ? Color.FromArgb("#2E7D32") : Color.FromArgb("#E65100"), 1),
                            CreateMetricColumn("🌫️ Ẩm khí", $"{r.AirHumidity:F1}%", isHumidOk ? Color.FromArgb("#0277BD") : Color.FromArgb("#E65100"), 2),
                            CreateMetricColumn("☀️ Ánh sáng", $"{r.LightLux:N0} lx", Color.FromArgb("#F57F17"), 3)
                        }
                    },
                    new BoxView { HeightRequest = 1, Color = Color.FromArgb("#F0F4F0") },
                    new Grid
                    {
                        ColumnDefinitions =
                        {
                            new ColumnDefinition { Width = GridLength.Star },
                            new ColumnDefinition { Width = GridLength.Auto }
                        },
                        Children =
                        {
                            new Label
                            {
                                Text = $"Độ rọi tán rừng: {AssessLight(r.LightLux)}",
                                FontSize = 11,
                                TextColor = Color.FromArgb("#556B58"),
                                VerticalOptions = LayoutOptions.Center
                            },
                            new Label
                            {
                                Text = $"🔋 {r.BatteryPct}% · 📶 {r.RssiDbm} dBm",
                                FontSize = 11,
                                TextColor = Colors.Gray,
                                HorizontalOptions = LayoutOptions.End,
                                VerticalOptions = LayoutOptions.Center
                            }
                        }
                    }
                }
            }
        };
    }

    private static string AssessLight(double lux) => lux switch
    {
        < 500 => "Râm mát sâu (Dưới tán rậm)",
        <= 3000 => "Tán che tối ưu (20-30% sáng)",
        _ => "Quá sáng (Cần che lưới sâm)"
    };

    private static VerticalStackLayout CreateMetricColumn(string title, string value, Color valueColor, int col)
    {
        var layout = new VerticalStackLayout
        {
            Spacing = 2,
            HorizontalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = title, FontSize = 10, TextColor = Color.FromArgb("#556B58"), HorizontalOptions = LayoutOptions.Center },
                new Label { Text = value, FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = valueColor, HorizontalOptions = LayoutOptions.Center }
            }
        };
        Grid.SetColumn(layout, col);
        return layout;
    }
}
