using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class FarmDeviceDetailPage : ContentPage
{
    private readonly ManagementService _management;
    private readonly ManagedDevice _device;
    private readonly VerticalStackLayout _historyContainer;
    private readonly Label _historySummaryLabel;
    private readonly Label _deviceCodeLabel;
    private readonly Label _deviceStatusLabel;
    private readonly Border _deviceStatusBorder;
    private readonly RefreshView _refreshView;
    private bool _isPopping = false;

    public FarmDeviceDetailPage(ManagementService management, ManagedDevice device)
    {
        _management = management;
        _device = device;
        Title = $"Chi Tiết: {device.DeviceCode}";
        BackgroundColor = Color.FromArgb("#F6F9F6");
        NavigationPage.SetHasNavigationBar(this, false);

        // Custom Top Bar with explicit Back button
        var topBar = new Border
        {
            Stroke = Colors.Transparent,
            BackgroundColor = Color.FromArgb("#1B5E20"),
            Padding = new Thickness(12, 10, 16, 10),
            Content = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = GridLength.Star }
                },
                ColumnSpacing = 8,
                Children =
                {
                    new Border
                    {
                        Stroke = Color.FromArgb("#81C784"),
                        BackgroundColor = Color.FromArgb("#2E7D32"),
                        StrokeShape = new RoundRectangle { CornerRadius = 8 },
                        Padding = new Thickness(10, 6),
                        VerticalOptions = LayoutOptions.Center,
                        Content = new Label
                        {
                            Text = "⬅️ Quay lại",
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
                    new VerticalStackLayout
                    {
                        VerticalOptions = LayoutOptions.Center,
                        Spacing = 1,
                        Children =
                        {
                            new Label
                            {
                                Text = device.DeviceCode,
                                FontSize = 16,
                                FontAttributes = FontAttributes.Bold,
                                TextColor = Colors.White
                            },
                            new Label
                            {
                                Text = "Thông số kỹ thuật & Lịch sử vi khí hậu",
                                FontSize = 11,
                                TextColor = Color.FromArgb("#C8E6C9")
                            }
                        }
                    }
                }
            }
        };
        Grid.SetColumn(topBar.Content as Grid, 0);

        var isActive = string.Equals(device.Status, "Active", StringComparison.OrdinalIgnoreCase);
        var statusColor = isActive ? Color.FromArgb("#2E7D32") : Color.FromArgb("#C62828");
        var statusBg = isActive ? Color.FromArgb("#E8F5E9") : Color.FromArgb("#FFEBEE");

        _deviceCodeLabel = new Label
        {
            Text = device.DeviceCode,
            FontSize = 20,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#1B5E20")
        };

        _deviceStatusLabel = new Label
        {
            Text = isActive ? "● Active (Online)" : "○ Offline",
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
                    new Grid
                    {
                        ColumnDefinitions =
                        {
                            new ColumnDefinition { Width = GridLength.Star },
                            new ColumnDefinition { Width = GridLength.Auto }
                        },
                        Children =
                        {
                            _deviceCodeLabel,
                            _deviceStatusBorder
                        }
                    },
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
                    },
                    new BoxView { HeightRequest = 1, Color = Color.FromArgb("#F0F4F0") },
                    new Grid
                    {
                        ColumnDefinitions =
                        {
                            new ColumnDefinition { Width = GridLength.Star },
                            new ColumnDefinition { Width = GridLength.Star }
                        },
                        ColumnSpacing = 8,
                        Children =
                        {
                            CreateActionButton("✏️ Chỉnh Sửa Thiết Bị", Color.FromArgb("#2E7D32"), async () => await EditDeviceAsync(), 0),
                            CreateActionButton("🗑️ Xóa Thiết Bị", Color.FromArgb("#C62828"), async () => await DeleteDeviceAsync(), 1)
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
        await LoadTelemetryHistoryAsync();
    }

    private async Task LoadTelemetryHistoryAsync()
    {
        _refreshView.IsRefreshing = true;
        try
        {
            var history = await _management.GetDeviceTelemetryHistoryAsync(_device.DeviceCode);
            _historyContainer.Children.Clear();

            var list = history.OrderByDescending(h => h.Timestamp).ToList();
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
            _historyContainer.Children.Clear();
            _historySummaryLabel.Text = "Không thể tải lịch sử dữ liệu";
            _historyContainer.Children.Add(new Label
            {
                Text = $"Thông báo: {ex.Message}",
                TextColor = Color.FromArgb("#C62828"),
                Padding = 20
            });
        }
        finally
        {
            _refreshView.IsRefreshing = false;
        }
    }

    private static Border CreateHistoryCard(DeviceHistoryItem item)
    {
        var isSoilOk = item.SoilMoisture >= 60 && item.SoilMoisture <= 80;
        var soilColor = isSoilOk ? Color.FromArgb("#2E7D32") : Color.FromArgb("#E65100");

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
                                Text = $"⏰ {item.Timestamp.ToLocalTime():HH:mm:ss · dd/MM/yyyy}",
                                FontSize = 13,
                                FontAttributes = FontAttributes.Bold,
                                TextColor = Color.FromArgb("#1B5E20")
                            },
                            new Label
                            {
                                Text = $"🔋 {item.BatteryPct}% · 📶 {item.RssiDbm} dBm",
                                FontSize = 11,
                                TextColor = Colors.Gray,
                                HorizontalOptions = LayoutOptions.End
                            }
                        }
                    },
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
        var newCode = await DisplayPromptAsync("Chỉnh sửa thiết bị", "Mã thiết bị:", initialValue: _device.DeviceCode);
        if (string.IsNullOrWhiteSpace(newCode)) return;

        var statusChoice = await DisplayActionSheet("Chọn trạng thái hoạt động:", "Giữ nguyên", null, "Active (Đang hoạt động)", "Inactive (Tạm ngưng)", "Maintenance (Bảo trì)");
        var newStatus = _device.Status;
        if (statusChoice.StartsWith("Active")) newStatus = "Active";
        else if (statusChoice.StartsWith("Inactive")) newStatus = "Inactive";
        else if (statusChoice.StartsWith("Maintenance")) newStatus = "Maintenance";

        var newDesc = await DisplayPromptAsync("Chỉnh sửa thiết bị", "Mô tả thiết bị:", initialValue: _device.Description ?? "Node quan trắc sâm");

        try
        {
            _device.DeviceCode = newCode.Trim().ToUpperInvariant();
            _device.Status = newStatus;
            _device.Description = newDesc?.Trim();
            await _management.UpdateDeviceAsync(_device.Id, _device);

            _deviceCodeLabel.Text = _device.DeviceCode;
            var isActive = string.Equals(_device.Status, "Active", StringComparison.OrdinalIgnoreCase);
            _deviceStatusLabel.Text = isActive ? "● Active (Online)" : "○ Offline";
            _deviceStatusLabel.TextColor = isActive ? Color.FromArgb("#2E7D32") : Color.FromArgb("#C62828");
            _deviceStatusBorder.BackgroundColor = isActive ? Color.FromArgb("#E8F5E9") : Color.FromArgb("#FFEBEE");
            Title = $"Chi Tiết: {_device.DeviceCode}";

            await DisplayAlert("Thành công", "Đã cập nhật thông tin thiết bị IoT.", "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Thông báo", ex.Message, "Đóng");
        }
    }

    private async Task DeleteDeviceAsync()
    {
        var confirm = await DisplayAlert("Xác nhận xóa", $"Bạn có chắc chắn muốn xóa thiết bị '{_device.DeviceCode}' không?", "Xóa", "Hủy");
        if (!confirm) return;

        try
        {
            await _management.DeleteDeviceAsync(_device.Id);
            await DisplayAlert("Thành công", "Đã xóa thiết bị IoT thành công.", "OK");
            await SafeGoBackAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlert("Thông báo", ex.Message, "Đóng");
        }
    }
}
