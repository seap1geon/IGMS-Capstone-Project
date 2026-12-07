using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class FarmDevicesPage : ContentView
{
    private readonly ManagementService _management;
    private readonly FarmManagerApi _api;
    private readonly TelemetryHubService _telemetryHub;
    private readonly RefreshView _refreshView;
    private readonly VerticalStackLayout _listContainer;
    private readonly Label _totalDevicesLabel;
    private readonly Label _activeDevicesLabel;
    private readonly Label _offlineDevicesLabel;
    private readonly Dictionary<int, (Border Badge, Label Label)> _connectivityBadges = [];
    private List<ManagedDevice> _devices = [];
    private List<GardenSummary> _gardens = [];
    private List<ParcelSummary> _parcels = [];
    private bool _isNavigating = false;

    public FarmDevicesPage(ManagementService management, FarmManagerApi api, TelemetryHubService telemetryHub)
    {
        _management = management;
        _api = api;
        _telemetryHub = telemetryHub;
        BackgroundColor = Color.FromArgb("#F6F9F6");

        var header = new Grid
        {
            Padding = new Thickness(20, 16, 20, 8),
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
                            Text = "Mạng Lưới Thiết Bị IoT",
                            FontSize = 22,
                            FontAttributes = FontAttributes.Bold,
                            TextColor = Color.FromArgb("#1B5E20")
                        },
                        new Label
                        {
                            Text = "Trạm cảm biến vi khí hậu & tủ van tưới sâm",
                            FontSize = 12,
                            TextColor = Color.FromArgb("#556B58")
                        }
                    }
                }
            }
        };

        _totalDevicesLabel = new Label { Text = "--", FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#2E7D32"), HorizontalOptions = LayoutOptions.Center };
        _activeDevicesLabel = new Label { Text = "--", FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#2E7D32"), HorizontalOptions = LayoutOptions.Center };
        _offlineDevicesLabel = new Label { Text = "--", FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#C62828"), HorizontalOptions = LayoutOptions.Center };

        var kpiGrid = new Grid
        {
            Padding = new Thickness(20, 0, 20, 14),
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star }
            },
            ColumnSpacing = 10,
            Children =
            {
                CreateKpiCard("📡 Tổng thiết bị", _totalDevicesLabel, 0),
                CreateKpiCard("🟢 Trực tuyến", _activeDevicesLabel, 1),
                CreateKpiCard("🔴 Mất kết nối", _offlineDevicesLabel, 2)
            }
        };

        _listContainer = new VerticalStackLayout { Spacing = 14, Padding = new Thickness(20, 0, 20, 96) };

        _refreshView = new RefreshView
        {
            RefreshColor = Color.FromArgb("#2E7D32"),
            Content = new ScrollView
            {
                Content = new VerticalStackLayout
                {
                    Children = { header, kpiGrid, _listContainer }
                }
            }
        };
        _refreshView.Refreshing += async (_, _) => await LoadDataAsync();

        // Thêm thiết bị bằng nút "+" nổi; sửa, xóa nằm trong menu "⋮" của từng thiết bị.
        Content = ManagerUi.Overlay(_refreshView, ManagerUi.Fab(AddDeviceAsync));
    }

    public async Task RefreshDataAsync()
    {
        await LoadDataAsync();
    }

    public async Task RefreshConnectivityAsync()
    {
        if (_devices.Count == 0) return;
        try
        {
            await _management.RefreshDeviceConnectivityAsync(_devices);
            foreach (var device in _devices)
            {
                if (!_connectivityBadges.TryGetValue(device.Id, out var badge)) continue;
                var isOnline = device.IsOnline;
                badge.Label.Text = isOnline ? "● Đang kết nối" : "○ Mất kết nối";
                badge.Label.TextColor = isOnline ? Color.FromArgb("#2E7D32") : Color.FromArgb("#C62828");
                badge.Badge.BackgroundColor = isOnline ? Color.FromArgb("#E8F5E9") : Color.FromArgb("#FFEBEE");
            }

            _activeDevicesLabel.Text = _devices.Count(device => device.IsOnline).ToString();
            _offlineDevicesLabel.Text = _devices.Count(device => !device.IsOnline).ToString();
        }
        catch (Exception)
        {
            // Keep the last known status if the periodic connectivity refresh fails.
        }
    }

    private async Task LoadDataAsync()
    {
        _refreshView.IsRefreshing = true;
        try
        {
            _gardens = await _management.GetGardensAsync();
            _parcels = await _management.GetParcelsAsync();
            _devices = await _management.GetDevicesAsync();
            await _management.RefreshDeviceConnectivityAsync(_devices);
            _listContainer.Children.Clear();
            _connectivityBadges.Clear();

            _totalDevicesLabel.Text = _devices.Count.ToString();
            _activeDevicesLabel.Text = _devices.Count(d => d.IsOnline).ToString();
            _offlineDevicesLabel.Text = _devices.Count(d => !d.IsOnline).ToString();

            if (_devices.Count == 0)
            {
                _listContainer.Children.Add(new Border
                {
                    Stroke = Color.FromArgb("#E0E0E0"),
                    StrokeShape = new RoundRectangle { CornerRadius = 14 },
                    BackgroundColor = Colors.White,
                    Padding = 24,
                    Content = new Label
                    {
                        Text = "Chưa có thiết bị IoT nào được kích hoạt. Nhấn nút + để đăng ký.",
                        HorizontalOptions = LayoutOptions.Center,
                        TextColor = Colors.Gray
                    }
                });
                return;
            }

            foreach (var device in _devices)
            {
                _listContainer.Children.Add(CreateDeviceCard(device));
            }
        }
        catch (Exception ex)
        {
            _listContainer.Children.Clear();
            _listContainer.Children.Add(new Label
            {
                Text = $"Lỗi tải dữ liệu thiết bị: {ex.Message}",
                TextColor = Color.FromArgb("#C62828"),
                Padding = 20
            });
        }
        finally
        {
            _refreshView.IsRefreshing = false;
        }
    }

    private static Border CreateKpiCard(string title, Label valueLabel, int column)
    {
        var border = new Border
        {
            Stroke = Color.FromArgb("#C8E6C9"),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            BackgroundColor = Colors.White,
            Padding = new Thickness(8, 10),
            Content = new VerticalStackLayout
            {
                Spacing = 2,
                Children =
                {
                    new Label { Text = title, FontSize = 11, TextColor = Color.FromArgb("#4E6B4F"), HorizontalOptions = LayoutOptions.Center },
                    valueLabel
                }
            }
        };
        Grid.SetColumn(border, column);
        return border;
    }

    private Border CreateDeviceCard(ManagedDevice device)
    {
        var isOnline = device.IsOnline;
        var statusColor = isOnline ? Color.FromArgb("#2E7D32") : Color.FromArgb("#C62828");
        var statusBg = isOnline ? Color.FromArgb("#E8F5E9") : Color.FromArgb("#FFEBEE");
        var statusText = isOnline ? "● Đang kết nối" : "○ Mất kết nối";
        var statusLabel = new Label
        {
            Text = statusText,
            FontSize = 11,
            FontAttributes = FontAttributes.Bold,
            TextColor = statusColor
        };
        var statusBadge = new Border
        {
            Stroke = Colors.Transparent,
            BackgroundColor = statusBg,
            StrokeShape = new RoundRectangle { CornerRadius = 999 },
            Padding = new Thickness(8, 4),
            VerticalOptions = LayoutOptions.Center,
            Content = statusLabel
        };
        _connectivityBadges[device.Id] = (statusBadge, statusLabel);

        var isRelay = (device.DeviceType ?? "").Contains("Relay", StringComparison.OrdinalIgnoreCase) ||
                      (device.DeviceType ?? "").Contains("Actuator", StringComparison.OrdinalIgnoreCase);
        var typeIcon = isRelay ? "⚡ Tủ Relay Tưới Sâm" : "🌱 Node Cảm Biến Đất & Khí";

        var cardBorder = new Border
        {
            Stroke = Color.FromArgb("#D0E7D2"),
            StrokeThickness = 1.2,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            BackgroundColor = Colors.White,
            Padding = new Thickness(16, 14)
        };

        var gardenInfo = _gardens.FirstOrDefault(g => g.Id == device.GardenId)?.Name ?? $"Vườn #{device.GardenId}";
        var parcelInfo = device.ParcelId.HasValue
            ? (_parcels.FirstOrDefault(p => p.Id == device.ParcelId.Value)?.Name ?? $"Lô #{device.ParcelId}")
            : "Chưa gắn vào lô";

        var headerRight = new HorizontalStackLayout
        {
            Spacing = 2,
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Start,
            Children =
            {
                statusBadge,
                ManagerUi.MoreButton(device.DeviceCode, () =>
                [
                    new ManagerUi.MenuAction("Điều khiển thiết bị", () => OpenDeviceControlAsync(device)),
                    new ManagerUi.MenuAction("Xem thông số vi khí hậu", () => OpenDeviceDetailAsync(device)),
                    new ManagerUi.MenuAction("Sửa thiết bị", () => EditDeviceAsync(device)),
                    new ManagerUi.MenuAction("Xóa thiết bị", () => DeleteDeviceAsync(device), Destructive: true)
                ])
            }
        };
        Grid.SetColumn(headerRight, 1);

        var cardContent = new VerticalStackLayout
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
                            Text = device.DeviceCode,
                            FontSize = 17,
                            FontAttributes = FontAttributes.Bold,
                            TextColor = Color.FromArgb("#1B5E20")
                        },
                        headerRight
                    }
                },
                new Label
                {
                    Text = $"{typeIcon} · {device.DeviceType ?? "Thiết bị IGMS"}",
                    FontSize = 13,
                    TextColor = Color.FromArgb("#424242")
                },
                new BoxView { HeightRequest = 1, Color = Color.FromArgb("#F0F4F0") },
                new VerticalStackLayout
                {
                    Spacing = 4,
                    Children =
                    {
                        new Label
                        {
                            Text = $"📍 {gardenInfo}",
                            FontSize = 12,
                            TextColor = Color.FromArgb("#556B58"),
                            HorizontalOptions = LayoutOptions.Fill,
                            LineBreakMode = LineBreakMode.WordWrap
                        },
                        new Label
                        {
                            Text = $"🌱 {parcelInfo}",
                            FontSize = 12,
                            TextColor = Color.FromArgb("#2E7D32"),
                            FontAttributes = FontAttributes.Bold,
                            HorizontalOptions = LayoutOptions.Fill,
                            LineBreakMode = LineBreakMode.WordWrap
                        }
                    }
                },
                new Label
                {
                    Text = "Chạm để xem thông số vi khí hậu ›",
                    FontSize = 12,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = Color.FromArgb("#2E7D32")
                }
            }
        };

        var cardTap = new TapGestureRecognizer();
        cardTap.Tapped += async (_, _) => await OpenDeviceDetailAsync(device);
        cardBorder.GestureRecognizers.Add(cardTap);

        cardBorder.Content = cardContent;
        return cardBorder;
    }

    private static Button CreateMiniBtn(string text, Color color, Func<Task> action, int col)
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
            Padding = new Thickness(10, 0),
            Command = new Command(async () => await action())
        };
        Grid.SetColumn(btn, col);
        return btn;
    }

    private async Task OpenDeviceDetailAsync(ManagedDevice device)
    {
        if (_isNavigating) return;
        _isNavigating = true;
        try
        {
            var nav = Application.Current?.MainPage?.Navigation;
            if (nav != null)
            {
                await MobileThemeStyler.PushAsync(nav, new FarmDeviceDetailPage(_management, device));
            }
        }
        finally
        {
            await Task.Delay(500);
            _isNavigating = false;
        }
    }

    private async Task OpenDeviceControlAsync(ManagedDevice managedDevice)
    {
        if (_isNavigating) return;
        _isNavigating = true;
        try
        {
            var controlData = await WorkspaceDialogs.RunWithLoadingAsync("Đang tải dữ liệu điều khiển…", async () =>
            {
                var overviewTask = _api.GetIrrigationOverviewAsync();
                var telemetryTask = _api.GetLatestTelemetryAsync();
                var overview = await overviewTask;
                var device = overview.Devices.FirstOrDefault(item => item.DeviceId == managedDevice.Id)
                    ?? overview.Devices.FirstOrDefault(item => string.Equals(item.DeviceCode, managedDevice.DeviceCode, StringComparison.OrdinalIgnoreCase));

                TelemetryReading? reading = null;
                try
                {
                    reading = (await telemetryTask)
                        .Where(item => string.Equals(item.DeviceId, managedDevice.DeviceCode, StringComparison.OrdinalIgnoreCase))
                        .MaxBy(item => item.Timestamp);
                }
                catch
                {
                    // The control page can still be opened with its last known device state when telemetry is unavailable.
                }

                return (Overview: overview, Device: device, Reading: reading);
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
            await Task.Delay(500);
            _isNavigating = false;
        }
    }

    private async Task AddDeviceAsync()
    {
        var nav = Application.Current?.MainPage?.Navigation;
        if (nav != null)
        {
            await MobileThemeStyler.PushAsync(nav, new FarmDeviceFormPage(_management, _gardens, _parcels, null, onSaved: async () => await LoadDataAsync()));
        }
    }

    private async Task EditDeviceAsync(ManagedDevice device)
    {
        var nav = Application.Current?.MainPage?.Navigation;
        if (nav != null)
        {
            await MobileThemeStyler.PushAsync(nav, new FarmDeviceFormPage(_management, _gardens, _parcels, device, onSaved: async () => await LoadDataAsync()));
        }
    }

    private async Task DeleteDeviceAsync(ManagedDevice device)
    {
        var page = Application.Current?.MainPage;
        if (page == null) return;

        var confirm = await page.DisplayAlert("Xác nhận xóa", $"Bạn có chắc chắn muốn xóa thiết bị '{device.DeviceCode}' không?", "Xóa", "Hủy");
        if (!confirm) return;

        try
        {
            await WorkspaceDialogs.RunWithLoadingAsync("Đang xóa thiết bị…", async () =>
            {
                await _management.DeleteDeviceAsync(device.Id);
                await LoadDataAsync();
            });
            await page.DisplayAlert("Thành công", "Đã xóa thiết bị IoT thành công.", "OK");
        }
        catch (Exception ex)
        {
            await page.DisplayAlert("Thông báo", ex.Message, "Đóng");
        }
    }
}
