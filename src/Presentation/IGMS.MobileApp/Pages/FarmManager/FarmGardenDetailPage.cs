using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class FarmGardenDetailPage : ContentPage
{
    private readonly ManagementService _management;
    private readonly GardenSummary _garden;
    private readonly VerticalStackLayout _parcelsContainer;
    private readonly RefreshView _refreshView;
    private readonly Label _locationLabel;
    private readonly Dictionary<int, (Border Badge, Label Label)> _deviceStatusBadges = [];
    private List<ParcelSummary> _visibleParcels = [];
    private CancellationTokenSource? _connectivityRefreshCts;
    private bool _isVisible;
    private bool _isPopping = false;

    public FarmGardenDetailPage(ManagementService management, GardenSummary garden)
    {
        _management = management;
        _garden = garden;
        Title = garden.Name;
        BackgroundColor = Color.FromArgb("#F6F9F6");
        NavigationPage.SetHasNavigationBar(this, false);

        // Custom Top Bar with Back Button (Clean, no name overlap)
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
                        Text = "Chi tiết Vườn Sâm",
                        FontSize = 14,
                        FontAttributes = FontAttributes.Bold,
                        TextColor = Color.FromArgb("#C8E6C9"),
                        VerticalOptions = LayoutOptions.Center
                    }
                }
            }
        };

        _locationLabel = new Label
        {
            Text = BuildLocationText(garden),
            FontSize = 13,
            TextColor = Color.FromArgb("#1565C0"),
            GestureRecognizers =
            {
                new TapGestureRecognizer { Command = new Command(async () => await OpenGardenMapAsync(directions: false)) }
            }
        };

        // Garden Header Card
        var gardenCard = new Border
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
                    new Label { Text = garden.Name, FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20") },
                    _locationLabel,
                    new Label { Text = $"⛰️ Độ cao: {garden.ElevationMeters?.ToString("N0") ?? "--"} m · Tổng diện tích: {garden.TotalParcelAreaSquareMeters:N0} m²", FontSize = 12, TextColor = Color.FromArgb("#2E7D32"), FontAttributes = FontAttributes.Bold },
                    new Grid
                    {
                        ColumnDefinitions =
                        {
                            new ColumnDefinition { Width = GridLength.Star },
                            new ColumnDefinition { Width = GridLength.Star }
                        },
                        ColumnSpacing = 10,
                        Children =
                        {
                            CreateActionButton("🗺️ Xem bản đồ", Color.FromArgb("#1565C0"), async () => await OpenGardenMapAsync(directions: false), 0),
                            CreateActionButton("🧭 Chỉ đường", Color.FromArgb("#1565C0"), async () => await OpenGardenMapAsync(directions: true), 1)
                        }
                    },
                }
            }
        };

        var parcelsHeader = new Grid
        {
            Padding = new Thickness(20, 10, 20, 8),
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
                        new Label { Text = "Danh Sách Lô Canh Tác", FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20") },
                        new Label { Text = "Các luống ươm và trồng sâm thuộc vườn này", FontSize = 12, TextColor = Color.FromArgb("#556B58") }
                    }
                }
            }
        };

        _parcelsContainer = new VerticalStackLayout { Spacing = 12, Padding = new Thickness(20, 0, 20, 96) };

        _refreshView = new RefreshView
        {
            RefreshColor = Color.FromArgb("#2E7D32"),
            Content = new ScrollView
            {
                Content = new VerticalStackLayout
                {
                    Children = { gardenCard, parcelsHeader, _parcelsContainer }
                }
            }
        };
        _refreshView.Refreshing += async (_, _) => await LoadParcelsAsync();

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

        // Sửa, xóa vườn trong menu "⋮" trên thanh tiêu đề; thêm lô bằng nút "+" nổi.
        ManagerUi.AddTrailing(topBar, ManagerUi.MoreButton(garden.Name, () =>
        [
            new ManagerUi.MenuAction("Quản lý nông hộ", async () =>
            {
                var auth = IPlatformApplication.Current?.Services.GetRequiredService<AuthService>()
                    ?? throw new InvalidOperationException("AuthService is not registered in the application services.");
                await MobileThemeStyler.PushAsync(Navigation, new FarmStaffPage(FarmManagerApi.Resolve(auth), _garden.Id));
            }),
            new ManagerUi.MenuAction("Sửa thông tin vườn", EditGardenAsync),
            new ManagerUi.MenuAction("Thêm lô vào vườn", AddParcelAsync),
            new ManagerUi.MenuAction("Xóa vườn", DeleteGardenAsync, Destructive: true)
        ], onDark: true));
        pageGrid.Add(ManagerUi.Fab(AddParcelAsync), 0, 1);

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

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _isVisible = true;
        await LoadParcelsAsync();
        StartConnectivityRefresh();
    }

    protected override void OnDisappearing()
    {
        _isVisible = false;
        _connectivityRefreshCts?.Cancel();
        _connectivityRefreshCts?.Dispose();
        _connectivityRefreshCts = null;
        base.OnDisappearing();
    }

    private void StartConnectivityRefresh()
    {
        if (!_isVisible || _connectivityRefreshCts is not null) return;
        _connectivityRefreshCts = new CancellationTokenSource();
        _ = RefreshConnectivityLoopAsync(_connectivityRefreshCts.Token);
    }

    private async Task RefreshConnectivityLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
                if (_isVisible) await RefreshDeviceConnectivityAsync();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Stop polling when the garden detail page is no longer visible.
        }
    }

    private async Task RefreshDeviceConnectivityAsync()
    {
        var devices = _visibleParcels.SelectMany(parcel => parcel.Devices).ToList();
        if (devices.Count == 0) return;
        try
        {
            await _management.RefreshDeviceConnectivityAsync(devices);
            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                foreach (var device in devices)
                {
                    if (!_deviceStatusBadges.TryGetValue(device.Id, out var badge)) continue;
                    badge.Label.Text = DeviceConnectivityText(device);
                    badge.Label.TextColor = device.IsOnline ? Color.FromArgb("#2E7D32") : Colors.Red;
                    badge.Badge.BackgroundColor = device.IsOnline ? Color.FromArgb("#F1F8E9") : Color.FromArgb("#FFEBEE");
                }
            });
        }
        catch (Exception)
        {
            // Keep the last known status if the periodic connectivity refresh fails.
        }
    }

    private async Task LoadParcelsAsync()
    {
        _refreshView.IsRefreshing = true;
        try
        {
            var all = await _management.GetParcelsAsync();
            await _management.RefreshDeviceConnectivityAsync(all.SelectMany(parcel => parcel.Devices));
            var parcels = all.Where(p => p.GardenId == _garden.Id || string.Equals(p.GardenName, _garden.Name, StringComparison.OrdinalIgnoreCase)).ToList();
            _visibleParcels = parcels;
            _deviceStatusBadges.Clear();

            _parcelsContainer.Children.Clear();
            if (parcels.Count == 0)
            {
                _parcelsContainer.Children.Add(new Border
                {
                    Stroke = Color.FromArgb("#E0E0E0"),
                    StrokeShape = new RoundRectangle { CornerRadius = 14 },
                    BackgroundColor = Colors.White,
                    Padding = 20,
                    Content = new Label { Text = "Vườn này hiện chưa có lô canh tác nào.", HorizontalOptions = LayoutOptions.Center, TextColor = Colors.Gray }
                });
                return;
            }

            foreach (var p in parcels)
            {
                _parcelsContainer.Children.Add(CreateParcelItemCard(p));
            }
        }
        catch (Exception ex)
        {
            _parcelsContainer.Children.Clear();
            _parcelsContainer.Children.Add(new Label { Text = $"Thông báo: {ex.Message}", TextColor = Color.FromArgb("#C62828"), Padding = 20 });
        }
        finally
        {
            _refreshView.IsRefreshing = false;
        }
    }

    private static string DeviceConnectivityText(ManagedDevice device) => device.Status switch
    {
        "Pending" => "Chờ kích hoạt",
        "Disabled" => "Ngừng sử dụng",
        _ => device.IsOnline ? "Đang kết nối" : "Mất kết nối"
    };

    private Border CreateParcelItemCard(ParcelSummary p)
    {
        var devicesLayout = new VerticalStackLayout { Spacing = 6 };
        if (p.Devices.Count > 0)
        {
            devicesLayout.Children.Add(new Label { Text = "📡 Thiết bị gắn tại lô (Nhấn để xem thông số):", FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#2E7D32") });
            foreach (var d in p.Devices)
            {
                var deviceName = new Label { Text = $"🔌 {d.DeviceCode} ({(d.DeviceType is "SensorNode" or "Sensor" or null or "" ? "Cảm biến" : d.DeviceType is "Actuator" or "ActuatorNode" ? "Bộ điều khiển" : d.DeviceType)})", FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20"), LineBreakMode = LineBreakMode.TailTruncation };
                var deviceStatus = new Label
                {
                    Text = DeviceConnectivityText(d),
                    FontSize = 11,
                    TextColor = d.IsOnline ? Color.FromArgb("#2E7D32") : Colors.Red,
                    HorizontalOptions = LayoutOptions.End
                };
                var deviceHeader = new Grid
                {
                    ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                    ColumnSpacing = 8,
                    Children = { deviceName, deviceStatus }
                };
                Grid.SetColumn(deviceStatus, 1);
                var devBadge = new Border
                {
                    Stroke = Color.FromArgb("#C8E6C9"),
                    BackgroundColor = Color.FromArgb("#F1F8E9"),
                    StrokeShape = new RoundRectangle { CornerRadius = 8 },
                    Padding = new Thickness(10, 6),
                    Content = deviceHeader
                };
                _deviceStatusBadges[d.Id] = (devBadge, deviceStatus);
                var tap = new TapGestureRecognizer();
                tap.Tapped += async (_, _) =>
                {
                    if (Navigation != null) await MobileThemeStyler.PushAsync(Navigation, new FarmDeviceDetailPage(_management, d));
                };
                devBadge.GestureRecognizers.Add(tap);
                devicesLayout.Children.Add(devBadge);
            }
        }
        else
        {
            devicesLayout.Children.Add(new Label { Text = "⚠️ Chưa có thiết bị cảm biến nào gắn vào lô này", FontSize = 11, TextColor = Colors.Gray });
        }

        var parcelRight = new HorizontalStackLayout
        {
            Spacing = 2,
            HorizontalOptions = LayoutOptions.End,
            Children =
            {
                new Label { Text = $"{p.AreaSquareMeters?.ToString("N0") ?? "--"} m²", FontSize = 12, TextColor = Color.FromArgb("#424242"), VerticalOptions = LayoutOptions.Center },
                ManagerUi.MoreButton(p.Name, () =>
                [
                    new ManagerUi.MenuAction("Sửa thông tin lô", () => EditParcelAsync(p)),
                    new ManagerUi.MenuAction("Xóa lô", () => DeleteParcelAsync(p), Destructive: true)
                ])
            }
        };
        Grid.SetColumn(parcelRight, 1);

        return new Border
        {
            Stroke = Color.FromArgb("#D0E7D2"),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            BackgroundColor = Colors.White,
            Padding = 16,
            Content = new VerticalStackLayout
            {
                Spacing = 8,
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
                            new Label { Text = p.Name, FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20") },
                            parcelRight
                        }
                    },
                    new Label { Text = $"Trạng thái: {p.CultivationStatus} · Ngưỡng tưới: {p.IrrigationThreshold:F0}%", FontSize = 12, TextColor = Color.FromArgb("#556B58") },
                    new BoxView { HeightRequest = 1, Color = Color.FromArgb("#F0F4F0") },
                    devicesLayout
                }
            }
        };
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

    private async Task EditGardenAsync()
    {
        await MobileThemeStyler.PushAsync(Navigation, new FarmGardenFormPage(_management, _garden, onSaved: async () =>
        {
            var refreshed = await _management.GetGardenByIdAsync(_garden.Id);
            if (refreshed != null)
            {
                _garden.Name = refreshed.Name;
                _garden.Location = refreshed.Location;
                _garden.Latitude = refreshed.Latitude;
                _garden.Longitude = refreshed.Longitude;
                _locationLabel.Text = BuildLocationText(_garden);
                _garden.ElevationMeters = refreshed.ElevationMeters;
                _garden.Description = refreshed.Description;
                _garden.MediaPath = refreshed.MediaPath;
            }
            await LoadParcelsAsync();
        }));
    }

    private static string BuildLocationText(GardenSummary garden)
    {
        var coordinates = GardenLocationHelper.Format(garden.Latitude, garden.Longitude);
        var address = string.IsNullOrWhiteSpace(garden.Location) ? "Chưa có địa chỉ" : garden.Location;
        return coordinates != null
            ? $"📍 {address}\n🧭 {coordinates} · chạm để mở Google Maps"
            : $"📍 {address} (chưa ghim tọa độ, bản đồ sẽ tìm theo địa chỉ)";
    }

    private async Task OpenGardenMapAsync(bool directions)
    {
        var uri = directions
            ? GardenLocationHelper.DirectionsUri(_garden.Latitude, _garden.Longitude, _garden.Location)
            : GardenLocationHelper.SearchUri(_garden.Latitude, _garden.Longitude, _garden.Location);
        if (uri == null)
        {
            await DisplayAlert("Chưa có vị trí", "Vườn chưa có tọa độ hoặc địa chỉ. Hãy chỉnh sửa vườn để thêm vị trí.", "Đóng");
            return;
        }

        try
        {
            await GardenLocationHelper.OpenAsync(uri);
        }
        catch (Exception ex)
        {
            await DisplayAlert("Không mở được bản đồ", ex.Message, "Đóng");
        }
    }

    private async Task AddParcelAsync()
    {
        await MobileThemeStyler.PushAsync(Navigation, new FarmParcelFormPage(_management, new List<GardenSummary> { _garden }, null, preselectedGardenId: _garden.Id, onSaved: async () => await LoadParcelsAsync()));
    }

    private async Task EditParcelAsync(ParcelSummary p)
    {
        await MobileThemeStyler.PushAsync(Navigation, new FarmParcelFormPage(_management, new List<GardenSummary> { _garden }, p, preselectedGardenId: _garden.Id, onSaved: async () => await LoadParcelsAsync()));
    }

    private async Task DeleteGardenAsync()
    {
        var confirm = await DisplayAlert("Xác nhận xóa", $"Bạn có chắc chắn muốn xóa vườn '{_garden.Name}' không?", "Xóa", "Hủy");
        if (!confirm) return;

        try
        {
            await WorkspaceDialogs.RunWithLoadingAsync("Đang xóa vườn…", () => _management.DeleteGardenAsync(_garden.Id));
            await DisplayAlert("Đã xóa", "Đã xóa vườn sâm thành công.", "OK");
            await SafeGoBackAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlert("Thông báo", ex.Message, "Đóng");
        }
    }

    private async Task DeleteParcelAsync(ParcelSummary p)
    {
        var confirm = await DisplayAlert("Xác nhận xóa", $"Bạn có chắc chắn muốn xóa lô '{p.Name}' không?", "Xóa", "Hủy");
        if (!confirm) return;

        try
        {
            await WorkspaceDialogs.RunWithLoadingAsync("Đang xóa lô…", () => _management.DeleteParcelAsync(p.Id));
            await DisplayAlert("Đã xóa", "Đã xóa lô sâm thành công.", "OK");
            await LoadParcelsAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlert("Thông báo", ex.Message, "Đóng");
        }
    }
}
