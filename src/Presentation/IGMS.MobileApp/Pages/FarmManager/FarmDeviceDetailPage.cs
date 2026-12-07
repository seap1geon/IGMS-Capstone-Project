using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class FarmDeviceDetailPage : ContentPage
{
    private static readonly TimeSpan AutoRefreshInterval = TimeSpan.FromSeconds(5);
    private readonly ManagementService _management;
    private readonly FarmManagerApi _api;
    private readonly TelemetryHubService _telemetryHub;
    private readonly ManagedDevice _device;
    private readonly VerticalStackLayout _historyContainer;
    private readonly Label _historySummaryLabel;
    private readonly Label _deviceCodeLabel;
    private readonly Label _deviceStatusLabel;
    private readonly Border _deviceStatusBorder;
    private readonly RefreshView _refreshView;
    private readonly SemaphoreSlim _historyLoadLock = new(1, 1);
    private CancellationTokenSource? _autoRefreshCts;
    private bool _isVisible;
    private bool _isPopping = false;
    private bool _isOpeningControl;

    public FarmDeviceDetailPage(ManagementService management, ManagedDevice device)
    {
        _management = management;
        var services = IPlatformApplication.Current?.Services
            ?? throw new InvalidOperationException("Mobile services are not available.");
        _api = services.GetRequiredService<FarmManagerApi>();
        _telemetryHub = services.GetRequiredService<TelemetryHubService>();
        _device = device;
        Title = $"Chi Tiết: {device.DeviceCode}";
        BackgroundColor = Color.FromArgb("#F6F9F6");
        NavigationPage.SetHasNavigationBar(this, false);

        // Custom Top Bar with Back Button (Clean, no text overlap)
        var topBar = new Border
        {
            Stroke = Colors.Transparent,
            BackgroundColor = Color.FromArgb("#1B5E20"),
            Padding = new Thickness(14, 10, 14, 10),
            Content = new HorizontalStackLayout
            {
                Spacing = 12,
                VerticalOptions = LayoutOptions.Center,
                Children =
                {
                    new Border
                    {
                        Stroke = Color.FromArgb("#81C784"),
                        BackgroundColor = Color.FromArgb("#2E7D32"),
                        StrokeShape = new RoundRectangle { CornerRadius = 8 },
                        Padding = new Thickness(12, 6),
                        VerticalOptions = LayoutOptions.Center,
                        Content = new Label
                        {
                            Text = "⬅️ Quay lại danh sách",
                            FontSize = 12,
                            FontAttributes = FontAttributes.Bold,
                            TextColor = Colors.White
                        },
                        GestureRecognizers =
                        {
                            new TapGestureRecognizer
                            {
                                Command = new Command(async () => await SafeGoBackAsync())
                            }
                        }
                    },
                    new Label
                    {
                        Text = "Chi tiết Thiết Bị IoT",
                        FontSize = 14,
                        FontAttributes = FontAttributes.Bold,
                        TextColor = Color.FromArgb("#C8E6C9"),
                        VerticalOptions = LayoutOptions.Center
                    }
                }
            }
        };

        var isOnline = device.IsOnline;
        var statusColor = isOnline ? Color.FromArgb("#2E7D32") : Color.FromArgb("#C62828");
        var statusBg = isOnline ? Color.FromArgb("#E8F5E9") : Color.FromArgb("#FFEBEE");

        _deviceCodeLabel = new Label
        {
            Text = device.DeviceCode,
            FontSize = 20,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#1B5E20")
        };

        _deviceStatusLabel = new Label
        {
            Text = isOnline ? "● Đang kết nối" : "○ Mất kết nối",
            FontSize = 12,
            FontAttributes = FontAttributes.Bold,
            TextColor = statusColor
        };

        _deviceStatusBorder = new Border
        {
            BackgroundColor = statusBg,
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            Padding = new Thickness(10, 4),
            HorizontalOptions = LayoutOptions.End,
            Content = _deviceStatusLabel
        };

        var deviceHeader = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8,
            Children = { _deviceCodeLabel, _deviceStatusBorder }
        };
        Grid.SetColumn(_deviceStatusBorder, 1);

        // Device Info Card
        var infoCard = new Border
        {
            Stroke = Color.FromArgb("#C8E6C9"),
            StrokeThickness = 1.2,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            BackgroundColor = Colors.White,
            Padding = 18,
            Margin = new Thickness(20, 16, 20, 10),
            Content = new VerticalStackLayout
            {
                Spacing = 10,
                Children =
                {
                    deviceHeader,
                    new Label
                    {
                        Text = $"Loại thiết bị: {device.DeviceType ?? "SensorNode"} · Giao thức MQTT v5",
                        FontSize = 13,
                        TextColor = Color.FromArgb("#424242")
                    },
                    new BoxView { HeightRequest = 1, Color = Color.FromArgb("#F0F4F0") },
                    new Grid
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
                        RowSpacing = 6,
                        Children =
                        {
                            CreateField("Vườn quản lý:", $"Vườn #{device.GardenId}", 0, 0),
                            CreateField("Lô canh tác:", device.ParcelId.HasValue ? $"Lô #{device.ParcelId}" : "Chưa gán lô", 0, 1),
                            CreateField("Firmware:", device.FirmwareVersion ?? "v1.2.4-esp32", 1, 0),
                            CreateField("Mô tả:", device.Description ?? "Node quan trắc sâm", 1, 1)
                        }
                    }
                }
            }
        };

        var historyHeader = new VerticalStackLayout
        {
            Padding = new Thickness(20, 8, 20, 6),
            Spacing = 2,
            Children =
            {
                new Label
                {
                    Text = "Lịch Sử Thu Thập Thông Số Vi Khí Hậu",
                    FontSize = 18,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = Color.FromArgb("#1B5E20")
                },
                new Label
                {
                    Text = "Chuỗi thông số vi khí hậu thu thập theo từng khoảng thời gian",
                    FontSize = 12,
                    TextColor = Color.FromArgb("#556B58")
                }
            }
        };

        _historySummaryLabel = new Label
        {
            Text = "Đang tải dữ liệu...",
            FontSize = 12,
            TextColor = Color.FromArgb("#616161"),
            Margin = new Thickness(20, 0, 20, 10)
        };

        _historyContainer = new VerticalStackLayout { Spacing = 10, Padding = new Thickness(20, 0, 20, 24) };

        _refreshView = new RefreshView
        {
            RefreshColor = Color.FromArgb("#2E7D32"),
            Content = new ScrollView
            {
                Content = new VerticalStackLayout
                {
                    Children = { infoCard, historyHeader, _historySummaryLabel, _historyContainer }
                }
            }
        };
        _refreshView.Refreshing += async (_, _) => await LoadTelemetryHistoryAsync();

        var pageGrid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Star }
            },
            Children =
            {
                topBar,
                _refreshView
            }
        };
        Grid.SetRow(topBar, 0);
        Grid.SetRow(_refreshView, 1);

        // Sửa, xóa thiết bị trong menu "⋮" trên thanh tiêu đề.
        ManagerUi.AddTrailing(topBar, ManagerUi.MoreButton(device.DeviceCode, () =>
        [
            new ManagerUi.MenuAction("Điều khiển thiết bị", OpenDeviceControlAsync),
            new ManagerUi.MenuAction("Sửa thiết bị", EditDeviceAsync),
            new ManagerUi.MenuAction("Xóa thiết bị", DeleteDeviceAsync, Destructive: true)
        ], onDark: true));

        Content = pageGrid;
    }

    protected override bool OnBackButtonPressed()
    {
        _ = SafeGoBackAsync();
        return true;
    }

    private async Task SafeGoBackAsync()
    {
        if (_isPopping) return;
        _isPopping = true;
        try
        {
            await Navigation.PopAsync();
        }
        catch
        {
            if (Application.Current?.MainPage?.Navigation != null)
            {
                await Application.Current.MainPage.Navigation.PopAsync();
            }
        }
        finally
        {
            _isPopping = false;
        }
    }

    private async Task OpenDeviceControlAsync()
    {
        if (_isOpeningControl) return;
        _isOpeningControl = true;
        try
        {
            var controlData = await WorkspaceDialogs.RunWithLoadingAsync("Đang tải dữ liệu điều khiển…", async () =>
            {
                var overviewTask = _api.GetIrrigationOverviewAsync();
                var telemetryTask = _api.GetLatestTelemetryAsync();
                var overview = await overviewTask;
                var irrigationDevice = overview.Devices.FirstOrDefault(item => item.DeviceId == _device.Id)
                    ?? overview.Devices.FirstOrDefault(item => string.Equals(item.DeviceCode, _device.DeviceCode, StringComparison.OrdinalIgnoreCase));

                TelemetryReading? reading = null;
                try
                {
                    reading = (await telemetryTask)
                        .Where(item => string.Equals(item.DeviceId, _device.DeviceCode, StringComparison.OrdinalIgnoreCase))
                        .MaxBy(item => item.Timestamp);
                }
                catch
                {
                    // Control remains available with the device's last known state when telemetry is unavailable.
                }

                return (Overview: overview, Device: irrigationDevice, Reading: reading);
            });

            if (controlData.Device is null)
            {
                await WorkspaceDialogs.DisplayAlertAsync("Điều khiển thiết bị", "Không tìm thấy thiết bị trong dữ liệu điều khiển của vườn.", "Đóng");
                return;
            }

            var isOnline = controlData.Reading is not null
                && TelemetryTimestamp.AsUtc(controlData.Reading.Timestamp) >= DateTime.UtcNow.AddMinutes(-15);
            await ManagerUi.PushAsync(new FarmManagerDeviceControlPage(
                _api,
                _telemetryHub,
                controlData.Device,
                controlData.Reading,
                isOnline,
                controlData.Overview.CanStartManual,
                controlData.Overview.MaxManualDurationSeconds));
        }
        catch (Exception exception)
        {
            await WorkspaceDialogs.DisplayAlertAsync("Không mở được điều khiển", exception.Message, "Đóng");
        }
        finally
        {
            _isOpeningControl = false;
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _isVisible = true;
        await LoadTelemetryHistoryAsync();
        if (_isVisible) StartAutoRefresh();
    }

    protected override void OnDisappearing()
    {
        _isVisible = false;
        StopAutoRefresh();
        base.OnDisappearing();
    }

    private async Task LoadTelemetryHistoryAsync(bool showRefreshIndicator = true)
    {
        if (!await _historyLoadLock.WaitAsync(0))
        {
            if (showRefreshIndicator) _refreshView.IsRefreshing = false;
            return;
        }
        if (showRefreshIndicator) _refreshView.IsRefreshing = true;
        try
        {
            var history = await _management.GetDeviceTelemetryHistoryAsync(_device.DeviceCode);
            _historyContainer.Children.Clear();

            var list = history.OrderByDescending(h => h.Timestamp).ToList();
            _device.LastTelemetryUtc = list.FirstOrDefault()?.Timestamp;
            UpdateDeviceConnectivityStatus();
            _historySummaryLabel.Text = $"Tổng cộng {list.Count} mốc thời gian thu thập dữ liệu gần nhất";

            if (list.Count == 0)
            {
                _historyContainer.Children.Add(new Border
                {
                    Stroke = Color.FromArgb("#E0E0E0"),
                    StrokeShape = new RoundRectangle { CornerRadius = 14 },
                    BackgroundColor = Colors.White,
                    Padding = 20,
                    Content = new Label
                    {
                        Text = "Thiết bị này chưa gửi bản ghi dữ liệu lịch sử nào.",
                        HorizontalOptions = LayoutOptions.Center,
                        TextColor = Colors.Gray
                    }
                });
                return;
            }

            foreach (var item in list)
            {
                _historyContainer.Children.Add(CreateHistoryCard(item));
            }
        }
        catch (Exception ex)
        {
            if (_historyContainer.Children.Count == 0)
            {
                _historySummaryLabel.Text = "Không thể tải lịch sử dữ liệu";
                _historyContainer.Children.Add(new Label
                {
                    Text = $"Thông báo: {ex.Message}",
                    TextColor = Color.FromArgb("#C62828"),
                    Padding = 20
                });
            }
            else
            {
                _historySummaryLabel.Text = "Chưa thể cập nhật; đang giữ các số đo đã tải.";
            }
        }
        finally
        {
            if (showRefreshIndicator) _refreshView.IsRefreshing = false;
            _historyLoadLock.Release();
        }
    }

    private void StartAutoRefresh()
    {
        if (!_isVisible || _autoRefreshCts is not null) return;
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
            while (true)
            {
                await Task.Delay(AutoRefreshInterval, cancellationToken);
                await MainThread.InvokeOnMainThreadAsync(() => LoadTelemetryHistoryAsync(showRefreshIndicator: false));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The device detail page is no longer visible.
        }
    }

    private static Border CreateHistoryCard(DeviceHistoryItem item)
    {
        var isSoilOk = item.SoilMoisture >= 60 && item.SoilMoisture <= 80;
        var soilColor = isSoilOk ? Color.FromArgb("#2E7D32") : Color.FromArgb("#E65100");
        var timestamp = new Label
        {
            Text = $"⏰ {item.Timestamp.ToLocalTime():HH:mm:ss · dd/MM/yyyy}",
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#1B5E20")
        };
        var radioInfo = new Label
        {
            Text = $"🔋 {item.BatteryPct}% · 📶 {item.RssiDbm} dBm",
            FontSize = 11,
            TextColor = Colors.Gray,
            HorizontalOptions = LayoutOptions.End
        };
        var historyHeader = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8,
            Children = { timestamp, radioInfo }
        };
        Grid.SetColumn(radioInfo, 1);

        return new Border
        {
            Stroke = Color.FromArgb("#E0ECE0"),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            BackgroundColor = Colors.White,
            Padding = new Thickness(14, 12),
            Content = new VerticalStackLayout
            {
                Spacing = 8,
                Children =
                {
                    historyHeader,
                    new BoxView { HeightRequest = 1, Color = Color.FromArgb("#F6F9F6") },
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
                            CreateMetricMini("Ẩm đất", $"{item.SoilMoisture:F1}%", soilColor, 0),
                            CreateMetricMini("Nhiệt độ", $"{item.AirTemp:F1}°C", Color.FromArgb("#2E7D32"), 1),
                            CreateMetricMini("Ẩm khí", $"{item.AirHumidity:F1}%", Color.FromArgb("#0277BD"), 2),
                            CreateMetricMini("Ánh sáng", $"{item.LightLux:N0} lx", Color.FromArgb("#F57F17"), 3)
                        }
                    }
                }
            }
        };
    }

    private static VerticalStackLayout CreateField(string caption, string value, int row, int col)
    {
        var layout = new VerticalStackLayout
        {
            Spacing = 1,
            Children =
            {
                new Label { Text = caption, FontSize = 11, TextColor = Color.FromArgb("#757575") },
                new Label { Text = value, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#212121") }
            }
        };
        Grid.SetRow(layout, row);
        Grid.SetColumn(layout, col);
        return layout;
    }

    private static VerticalStackLayout CreateMetricMini(string label, string val, Color valColor, int col)
    {
        var layout = new VerticalStackLayout
        {
            Spacing = 2,
            HorizontalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = label, FontSize = 10, TextColor = Color.FromArgb("#757575"), HorizontalOptions = LayoutOptions.Center },
                new Label { Text = val, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = valColor, HorizontalOptions = LayoutOptions.Center }
            }
        };
        Grid.SetColumn(layout, col);
        return layout;
    }

    private static Button CreateActionButton(string text, Color color, Func<Task> action, int column)
    {
        var btn = new Button
        {
            Text = text,
            FontSize = 11,
            FontAttributes = FontAttributes.Bold,
            BackgroundColor = Colors.Transparent,
            TextColor = color,
            BorderColor = color,
            BorderWidth = 1,
            CornerRadius = 8,
            HeightRequest = 34,
            Command = new Command(async () => await action())
        };
        Grid.SetColumn(btn, column);
        return btn;
    }

    private async Task EditDeviceAsync()
    {
        var gardens = await _management.GetGardensAsync();
        var parcels = await _management.GetParcelsAsync();
        await MobileThemeStyler.PushAsync(Navigation, new FarmDeviceFormPage(_management, gardens, parcels, _device, onSaved: async () =>
        {
            var refreshed = await _management.GetDeviceByIdAsync(_device.Id);
            if (refreshed != null)
            {
                _device.DeviceCode = refreshed.DeviceCode;
                _device.Status = refreshed.Status;
                _device.Description = refreshed.Description;
                _device.FirmwareVersion = refreshed.FirmwareVersion;
                _device.GardenId = refreshed.GardenId;
                _device.ParcelId = refreshed.ParcelId;
                _device.DeviceType = refreshed.DeviceType;
            }
            _deviceCodeLabel.Text = _device.DeviceCode;
            UpdateDeviceConnectivityStatus();
        }));
    }

    private void UpdateDeviceConnectivityStatus()
    {
        var isOnline = _device.IsOnline;
        _deviceStatusLabel.Text = isOnline ? "● Đang kết nối" : "○ Mất kết nối";
        _deviceStatusLabel.TextColor = isOnline ? Color.FromArgb("#2E7D32") : Color.FromArgb("#C62828");
        _deviceStatusBorder.BackgroundColor = isOnline ? Color.FromArgb("#E8F5E9") : Color.FromArgb("#FFEBEE");
    }

    private async Task DeleteDeviceAsync()
    {
        var confirm = await DisplayAlert("Xác nhận xóa", $"Bạn có chắc chắn muốn xóa thiết bị '{_device.DeviceCode}' không?", "Xóa", "Hủy");
        if (!confirm) return;

        try
        {
            await WorkspaceDialogs.RunWithLoadingAsync("Đang xóa thiết bị…", () => _management.DeleteDeviceAsync(_device.Id));
            await DisplayAlert("Thành công", "Đã xóa thiết bị IoT thành công.", "OK");
            await SafeGoBackAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlert("Thông báo", ex.Message, "Đóng");
        }
    }
}
