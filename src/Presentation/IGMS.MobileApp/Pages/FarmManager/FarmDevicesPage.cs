using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class FarmDevicesPage : ContentView
{
    private readonly ManagementService _management;
    private readonly RefreshView _refreshView;
    private readonly VerticalStackLayout _listContainer;
    private readonly Label _totalDevicesLabel;
    private readonly Label _activeDevicesLabel;
    private readonly Label _offlineDevicesLabel;
    private List<ManagedDevice> _devices = [];
    private List<GardenSummary> _gardens = [];
    private List<ParcelSummary> _parcels = [];
    private bool _isNavigating = false;

    public FarmDevicesPage(ManagementService management)
    {
        _management = management;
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
                },
                new Button
                {
                    Text = "+ Thêm Thiết Bị",
                    FontSize = 12,
                    FontAttributes = FontAttributes.Bold,
                    BackgroundColor = Color.FromArgb("#2E7D32"),
                    TextColor = Colors.White,
                    CornerRadius = 10,
                    HeightRequest = 38,
                    Padding = new Thickness(14, 0),
                    HorizontalOptions = LayoutOptions.End,
                    VerticalOptions = LayoutOptions.Center,
                    Command = new Command(async () => await AddDeviceAsync())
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
                CreateKpiCard("🟢 Hoạt động", _activeDevicesLabel, 1),
                CreateKpiCard("🔴 Ngoại tuyến", _offlineDevicesLabel, 2)
            }
        };

        _listContainer = new VerticalStackLayout { Spacing = 14, Padding = new Thickness(20, 0, 20, 24) };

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

        Content = _refreshView;
    }

    public async Task RefreshDataAsync()
    {
        await LoadDataAsync();
    }

    private async Task LoadDataAsync()
    {
        _refreshView.IsRefreshing = true;
        try
        {
            _gardens = await _management.GetGardensAsync();
            _parcels = await _management.GetParcelsAsync();
            _devices = await _management.GetDevicesAsync();
            _listContainer.Children.Clear();

            _totalDevicesLabel.Text = _devices.Count.ToString();
            _activeDevicesLabel.Text = _devices.Count(d => string.Equals(d.Status, "Active", StringComparison.OrdinalIgnoreCase)).ToString();
            _offlineDevicesLabel.Text = _devices.Count(d => !string.Equals(d.Status, "Active", StringComparison.OrdinalIgnoreCase)).ToString();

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
                        Text = "Chưa có thiết bị IoT nào được kích hoạt. Nhấn '+ Thêm Thiết Bị' để đăng ký.",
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
        var isActive = string.Equals(device.Status, "Active", StringComparison.OrdinalIgnoreCase);
        var statusColor = isActive ? Color.FromArgb("#2E7D32") : Color.FromArgb("#C62828");
        var statusBg = isActive ? Color.FromArgb("#E8F5E9") : Color.FromArgb("#FFEBEE");
        var statusText = isActive ? "● Active (Online)" : "○ Offline";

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
                new Label
                {
                    Text = $"{typeIcon} · {device.DeviceType ?? "Thiết bị IGMS"}",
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
                    Children =
                    {
                        new Label
                        {
                            Text = $"📍 {gardenInfo}",
                            FontSize = 12,
                            TextColor = Color.FromArgb("#556B58"),
                            VerticalOptions = LayoutOptions.Center
                        },
                        new Label
                        {
                            Text = $"🌱 {parcelInfo}",
                            FontSize = 12,
                            TextColor = Color.FromArgb("#2E7D32"),
                            FontAttributes = FontAttributes.Bold,
                            HorizontalOptions = LayoutOptions.End,
                            VerticalOptions = LayoutOptions.Center
                        }
                    }
                },
                new BoxView { HeightRequest = 1, Color = Color.FromArgb("#F0F4F0") },
                new Grid
                {
                    ColumnDefinitions =
                    {
                        new ColumnDefinition { Width = GridLength.Star },
                        new ColumnDefinition { Width = GridLength.Auto },
                        new ColumnDefinition { Width = GridLength.Auto }
                    },
                    ColumnSpacing = 8,
                    Children =
                    {
                        new Button
                        {
                            Text = "📊 Xem Thông Số Vi Khí Hậu",
                            FontSize = 11,
                            FontAttributes = FontAttributes.Bold,
                            BackgroundColor = Color.FromArgb("#E8F5E9"),
                            TextColor = Color.FromArgb("#1B5E20"),
                            CornerRadius = 8,
                            HeightRequest = 34,
                            Command = new Command(async () => await OpenDeviceDetailAsync(device))
                        },
                        CreateMiniBtn("✏️ Sửa", Color.FromArgb("#2E7D32"), async () => await EditDeviceAsync(device), 1),
                        CreateMiniBtn("🗑️ Xóa", Color.FromArgb("#C62828"), async () => await DeleteDeviceAsync(device), 2)
                    }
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
                await nav.PushAsync(new FarmDeviceDetailPage(_management, device));
            }
        }
        finally
        {
            await Task.Delay(500);
            _isNavigating = false;
        }
    }

    private async Task AddDeviceAsync()
    {
        var page = Application.Current?.MainPage;
        if (page == null) return;

        if (_gardens.Count == 0)
        {
            await page.DisplayAlert("Thông báo", "Vui lòng thêm ít nhất một Vườn sâm trước khi gán thiết bị.", "Đóng");
            return;
        }

        var code = await page.DisplayPromptAsync("Thêm thiết bị IoT", "Nhập mã thiết bị (VD: ESP32_ZONE_A_03):");
        if (string.IsNullOrWhiteSpace(code)) return;

        var typeChoice = await page.DisplayActionSheet("Chọn loại thiết bị IoT:", "Hủy", null, "SensorNode (Node Cảm Biến Vi Khí Hậu)", "ActuatorRelay (Tủ Van Bơm Relay)");
        if (string.IsNullOrWhiteSpace(typeChoice) || typeChoice == "Hủy") return;
        var deviceType = typeChoice.StartsWith("ActuatorRelay") ? "ActuatorRelay" : "SensorNode";

        GardenSummary? selectedGarden = null;
        if (_gardens.Count == 1)
        {
            selectedGarden = _gardens[0];
        }
        else
        {
            var gardenNames = _gardens.Select(g => g.Name).ToArray();
            var selectedGardenName = await page.DisplayActionSheet("Chọn Vườn sâm trực thuộc:", "Hủy", null, gardenNames);
            if (string.IsNullOrWhiteSpace(selectedGardenName) || selectedGardenName == "Hủy") return;
            selectedGarden = _gardens.FirstOrDefault(g => g.Name == selectedGardenName);
        }

        if (selectedGarden == null)
        {
            await page.DisplayAlert("Thông báo", "Chưa chọn được Vườn sâm hợp lệ.", "Đóng");
            return;
        }

        // Chọn Lô sâm (tùy chọn)
        int? parcelId = null;
        var parcelsInGarden = _parcels.Where(p => p.GardenId == selectedGarden.Id).ToList();
        if (parcelsInGarden.Count > 0)
        {
            var parcelOptions = new List<string> { "Không gắn lô (Chỉ thuộc vườn)" };
            parcelOptions.AddRange(parcelsInGarden.Select(p => p.Name));
            var selectedParcel = await page.DisplayActionSheet("Gắn vào Lô sâm canh tác:", "Bỏ qua", null, parcelOptions.ToArray());
            if (!string.IsNullOrWhiteSpace(selectedParcel) && selectedParcel != "Bỏ qua" && !selectedParcel.StartsWith("Không gắn"))
            {
                var matched = parcelsInGarden.FirstOrDefault(p => p.Name == selectedParcel);
                if (matched != null) parcelId = matched.Id;
            }
        }

        try
        {
            await _management.CreateDeviceAsync(new ManagedDevice
            {
                DeviceCode = code.Trim().ToUpperInvariant(),
                DeviceType = deviceType,
                Status = "Active",
                GardenId = selectedGarden.Id,
                ParcelId = parcelId,
                FirmwareVersion = "v1.2.4-esp32",
                Description = $"Thiết bị {deviceType} quan trắc sâm Ngọc Linh tại {selectedGarden.Name}"
            });
            await page.DisplayAlert("Thành công", $"Đã đăng ký thiết bị '{code.Trim().ToUpperInvariant()}' thành công.", "OK");
            await LoadDataAsync();
        }
        catch (Exception ex)
        {
            await page.DisplayAlert("Thông báo", ex.Message, "Đóng");
        }
    }

    private async Task EditDeviceAsync(ManagedDevice device)
    {
        var page = Application.Current?.MainPage;
        if (page == null) return;

        var newCode = await page.DisplayPromptAsync("Chỉnh sửa thiết bị", "Mã thiết bị:", initialValue: device.DeviceCode);
        if (string.IsNullOrWhiteSpace(newCode)) return;

        var statusChoice = await page.DisplayActionSheet("Chọn trạng thái kết nối:", "Giữ nguyên", null, "Active (Đang hoạt động)", "Inactive (Tạm ngưng)", "Maintenance (Bảo trì)");
        var newStatus = device.Status;
        if (statusChoice.StartsWith("Active")) newStatus = "Active";
        else if (statusChoice.StartsWith("Inactive")) newStatus = "Inactive";
        else if (statusChoice.StartsWith("Maintenance")) newStatus = "Maintenance";

        var newDesc = await page.DisplayPromptAsync("Chỉnh sửa thiết bị", "Mô tả / Vị trí gắn:", initialValue: device.Description ?? "Node quan trắc");

        try
        {
            device.DeviceCode = newCode.Trim().ToUpperInvariant();
            device.Status = newStatus;
            device.Description = newDesc?.Trim();
            await _management.UpdateDeviceAsync(device.Id, device);
            await page.DisplayAlert("Thành công", "Đã cập nhật thông tin thiết bị.", "OK");
            await LoadDataAsync();
        }
        catch (Exception ex)
        {
            await page.DisplayAlert("Thông báo", ex.Message, "Đóng");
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
            await _management.DeleteDeviceAsync(device.Id);
            await page.DisplayAlert("Thành công", "Đã xóa thiết bị IoT thành công.", "OK");
            await LoadDataAsync();
        }
        catch (Exception ex)
        {
            await page.DisplayAlert("Thông báo", ex.Message, "Đóng");
        }
    }
}
