using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class FarmParcelsPage : ContentView
{
    private readonly ManagementService _management;
    private readonly FarmManagerApi _api;
    private readonly RefreshView _refreshView;
    private readonly VerticalStackLayout _listContainer;
    private readonly OptionSelector _gardenFilterPicker;
    private List<ParcelSummary> _allParcels = [];
    private List<GardenSummary> _gardens = [];
    private readonly Dictionary<int, (Border Badge, Label Label)> _deviceStatusBadges = [];
    private bool _isNavigating = false;

    public FarmParcelsPage(ManagementService management, FarmManagerApi api)
    {
        _management = management;
        _api = api;
        BackgroundColor = Color.FromArgb("#F6F9F6");

        var titleStack = new VerticalStackLayout
        {
            Spacing = 2,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label
                {
                    Text = "Lô Sâm & Thiết Bị Gắn Kèm",
                    FontSize = 20,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = Color.FromArgb("#1B5E20")
                },
                new Label
                {
                    Text = "Phân nhóm theo từng vườn sâm, hiển thị IoT tại luống",
                    FontSize = 11,
                    TextColor = Color.FromArgb("#556B58")
                }
            }
        };
        Grid.SetColumn(titleStack, 0);


        var header = new Grid
        {
            Padding = new Thickness(20, 16, 20, 8),
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto }
            },
            Children = { titleStack }
        };

        _gardenFilterPicker = new OptionSelector
        {
            Title = "Lọc hiển thị theo vườn sâm",
            TextColor = Color.FromArgb("#1B5E20"),
            TitleColor = Colors.Gray,
            BackgroundColor = Colors.White
        };
        _gardenFilterPicker.Borderless = true;
        _gardenFilterPicker.SelectedIndexChanged += (_, _) => RenderGroupedParcels();

        var filterBorder = new Border
        {
            Margin = new Thickness(20, 0, 20, 12),
            Stroke = Color.FromArgb("#C8E6C9"),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            BackgroundColor = Colors.White,
            Padding = new Thickness(14, 4),
            Content = _gardenFilterPicker
        };

        _listContainer = new VerticalStackLayout { Spacing = 16, Padding = new Thickness(20, 0, 20, 96) };

        _refreshView = new RefreshView
        {
            RefreshColor = Color.FromArgb("#2E7D32"),
            Content = new ScrollView
            {
                Content = new VerticalStackLayout
                {
                    Children = { header, filterBorder, _listContainer }
                }
            }
        };
        _refreshView.Refreshing += async (_, _) => await LoadDataAsync();

        // Thêm lô bằng nút "+" nổi; sửa, xóa nằm trong menu "⋮" của từng lô.
        Content = ManagerUi.Overlay(_refreshView, ManagerUi.Fab(AddParcelAsync));
    }

    public async Task RefreshDataAsync()
    {
        await LoadDataAsync();
    }

    public async Task RefreshConnectivityAsync()
    {
        var devices = _allParcels.SelectMany(parcel => parcel.Devices).ToList();
        if (devices.Count == 0) return;
        try
        {
            await _management.RefreshDeviceConnectivityAsync(devices);
            foreach (var device in devices)
            {
                if (!_deviceStatusBadges.TryGetValue(device.Id, out var badge)) continue;
                var isOnline = device.IsOnline;
                badge.Label.Text = isOnline ? "● Trực tuyến" : "○ Mất kết nối";
                badge.Label.TextColor = isOnline ? Color.FromArgb("#2E7D32") : Color.FromArgb("#C62828");
                badge.Badge.BackgroundColor = isOnline ? Color.FromArgb("#F1F8E9") : Color.FromArgb("#FFEBEE");
            }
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
            _allParcels = await _management.GetParcelsAsync();
            await _management.RefreshDeviceConnectivityAsync(_allParcels.SelectMany(parcel => parcel.Devices));

            _gardenFilterPicker.Items.Clear();
            _gardenFilterPicker.Items.Add("Tất cả các vườn sâm");
            foreach (var g in _gardens)
            {
                _gardenFilterPicker.Items.Add(g.Name);
            }
            _gardenFilterPicker.SelectedIndex = 0;

            RenderGroupedParcels();
        }
        catch (Exception ex)
        {
            _listContainer.Children.Clear();
            _listContainer.Children.Add(new Label
            {
                Text = $"Lỗi tải dữ liệu lô sâm: {ex.Message}",
                TextColor = Color.FromArgb("#C62828"),
                Padding = 20
            });
        }
        finally
        {
            _refreshView.IsRefreshing = false;
        }
    }

    private void RenderGroupedParcels()
    {
        _deviceStatusBadges.Clear();
        _listContainer.Children.Clear();
        var selectedIdx = _gardenFilterPicker.SelectedIndex;
        var filtered = (selectedIdx > 0 && selectedIdx - 1 < _gardens.Count)
            ? _allParcels.Where(p => string.Equals(p.GardenName, _gardens[selectedIdx - 1].Name, StringComparison.OrdinalIgnoreCase)).ToList()
            : _allParcels;

        if (filtered.Count == 0)
        {
            _listContainer.Children.Add(new Border
            {
                Stroke = Color.FromArgb("#E0E0E0"),
                StrokeShape = new RoundRectangle { CornerRadius = 14 },
                BackgroundColor = Colors.White,
                Padding = 24,
                Content = new Label
                {
                    Text = "Không tìm thấy lô sâm nào phù hợp.",
                    HorizontalOptions = LayoutOptions.Center,
                    TextColor = Colors.Gray
                }
            });
            return;
        }

        // Nhóm theo Tên Vườn để TÊN VƯỜN CHỈ HIỆN 1 LẦN DUY NHẤT
        var groups = filtered
            .GroupBy(p => string.IsNullOrWhiteSpace(p.GardenName) ? "Vườn Chưa Đặt Tên" : p.GardenName)
            .OrderBy(g => g.Key);

        foreach (var group in groups)
        {
            var gardenName = group.Key;
            var parcelsInGarden = group.ToList();

            // HEADER VƯỜN DUY NHẤT CHO CẢ NHÓM LÔ NÀY
            var gardenHeaderBanner = new Border
            {
                Stroke = Colors.Transparent,
                StrokeShape = new RoundRectangle { CornerRadius = 14 },
                BackgroundColor = Color.FromArgb("#1B5E20"),
                Padding = new Thickness(16, 12),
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
                            Spacing = 1,
                            Children =
                            {
                                new Label
                                {
                                    Text = $"🌿 {gardenName.ToUpper()}",
                                    FontSize = 15,
                                    FontAttributes = FontAttributes.Bold,
                                    TextColor = Colors.White
                                },
                                new Label
                                {
                                    Text = $"Tổng {parcelsInGarden.Count} lô · {parcelsInGarden.Sum(p => p.AreaSquareMeters ?? 0):N0} m² diện tích",
                                    FontSize = 11,
                                    TextColor = Color.FromArgb("#C8E6C9")
                                }
                            }
                        },
                        new Label
                        {
                            Text = "🌱 VƯỜN SÂM",
                            FontSize = 11,
                            FontAttributes = FontAttributes.Bold,
                            TextColor = Color.FromArgb("#81C784"),
                            HorizontalOptions = LayoutOptions.End,
                            VerticalOptions = LayoutOptions.Center
                        }
                    }
                }
            };
            var gardenBannerGrid = (Grid)gardenHeaderBanner.Content!;
            gardenBannerGrid.SetColumn(gardenBannerGrid.Children[1], 1);

            var groupContainer = new VerticalStackLayout
            {
                Spacing = 10,
                Children = { gardenHeaderBanner }
            };

            // Dưới Header vườn là các card lô canh tác con
            foreach (var parcel in parcelsInGarden)
            {
                groupContainer.Children.Add(CreateParcelCard(parcel));
            }

            _listContainer.Children.Add(groupContainer);
        }
    }

    private Border CreateParcelCard(ParcelSummary parcel)
    {
        var statusColor = parcel.CultivationStatus switch
        {
            "Growing" => Color.FromArgb("#2E7D32"),
            "Dormant" => Color.FromArgb("#7B1FA2"),
            "Harvested" => Color.FromArgb("#E65100"),
            _ => Color.FromArgb("#455A64")
        };

        var statusBg = parcel.CultivationStatus switch
        {
            "Growing" => Color.FromArgb("#E8F5E9"),
            "Dormant" => Color.FromArgb("#F3E5F5"),
            "Harvested" => Color.FromArgb("#FFF3E0"),
            _ => Color.FromArgb("#ECEFF1")
        };

        var statusText = parcel.CultivationStatus switch
        {
            "Growing" => "Đang Sinh Trưởng",
            "Dormant" => "Ngủ Đông",
            "Harvested" => "Đã Thu Hoạch",
            _ => parcel.CultivationStatus
        };

        // Danh sách thiết bị gắn vào lô đó (mỗi lô nó hiện thiết bị nào gắn vào lô đó)
        var devicesStack = new VerticalStackLayout { Spacing = 6 };
        if (parcel.Devices.Count > 0)
        {
            devicesStack.Children.Add(new Label
            {
                Text = "📡 Thiết bị IoT gắn tại lô (Nhấn để xem chi tiết & thông số):",
                FontSize = 11,
                FontAttributes = FontAttributes.Bold,
                TextColor = Color.FromArgb("#2E7D32")
            });

            foreach (var dev in parcel.Devices)
            {
                var isOnline = dev.IsOnline;
                var deviceStatusLabel = new Label
                {
                    Text = isOnline ? "● Trực tuyến" : "○ Mất kết nối",
                    FontSize = 11,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = isOnline ? Color.FromArgb("#2E7D32") : Color.FromArgb("#C62828"),
                    HorizontalOptions = LayoutOptions.End,
                    VerticalOptions = LayoutOptions.Center
                };
                var devBadge = new Border
                {
                    Stroke = Color.FromArgb("#C8E6C9"),
                    StrokeThickness = 1,
                    BackgroundColor = isOnline ? Color.FromArgb("#F1F8E9") : Color.FromArgb("#FFEBEE"),
                    StrokeShape = new RoundRectangle { CornerRadius = 10 },
                    Padding = new Thickness(12, 8),
                    Content = new Grid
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
                                Text = $"🔌 {dev.DeviceCode}  ({(dev.DeviceType is "SensorNode" or "Sensor" or null or "" ? "Cảm biến" : dev.DeviceType is "Actuator" or "ActuatorNode" ? "Bộ điều khiển" : dev.DeviceType)})",
                                FontSize = 12,
                                FontAttributes = FontAttributes.Bold,
                                TextColor = Color.FromArgb("#1B5E20"),
                                VerticalOptions = LayoutOptions.Center
                            },
                            deviceStatusLabel
                        }
                    }
                };
                _deviceStatusBadges[dev.Id] = (devBadge, deviceStatusLabel);
                var deviceBadgeGrid = (Grid)devBadge.Content!;
                deviceBadgeGrid.SetColumn(deviceBadgeGrid.Children[1], 1);

                // Nhấn vào thiết bị -> chuyển sang xem chi tiết thiết bị đó tại phần thiết bị
                var devTap = new TapGestureRecognizer();
                devTap.Tapped += async (_, _) => await OpenDeviceDetailAsync(dev);
                devBadge.GestureRecognizers.Add(devTap);

                devicesStack.Children.Add(devBadge);
            }
        }
        else
        {
            devicesStack.Children.Add(new Label
            {
                Text = "⚠️ Chưa có thiết bị IoT nào được gắn vào lô này.",
                FontSize = 11,
                TextColor = Colors.Gray
            });
        }

        var headerRight = new HorizontalStackLayout
        {
            Spacing = 2,
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Start,
            Children =
            {
                new Border
                {
                    Stroke = Colors.Transparent,
                    BackgroundColor = statusBg,
                    StrokeShape = new RoundRectangle { CornerRadius = 999 },
                    Padding = new Thickness(8, 4),
                    VerticalOptions = LayoutOptions.Center,
                    Content = new Label
                    {
                        Text = statusText,
                        FontSize = 11,
                        FontAttributes = FontAttributes.Bold,
                        TextColor = statusColor
                    }
                },
                ManagerUi.MoreButton(parcel.Name, () =>
                [
                    new ManagerUi.MenuAction("Hồ sơ khí hậu & lịch sử", () => ManagerUi.PushAsync(new FarmParcelClimatePage(_api, parcel))),
                    new ManagerUi.MenuAction("Sửa thông tin lô", () => EditParcelAsync(parcel)),
                    new ManagerUi.MenuAction("Xóa lô", () => DeleteParcelAsync(parcel), Destructive: true)
                ])
            }
        };
        Grid.SetColumn(headerRight, 1);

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
                                Text = parcel.Name,
                                FontSize = 17,
                                FontAttributes = FontAttributes.Bold,
                                TextColor = Color.FromArgb("#1B5E20")
                            },
                            headerRight
                        }
                    },
                    CreateParcelMetricsGrid(parcel),
                    new BoxView { HeightRequest = 1, Color = Color.FromArgb("#F0F4F0") },
                    devicesStack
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

    private static Grid CreateParcelMetricsGrid(ParcelSummary parcel)
    {
        var areaText = parcel.AreaSquareMeters.HasValue && parcel.AreaSquareMeters.Value > 0
            ? $"{parcel.AreaSquareMeters.Value:N0} m²"
            : "-- m²";

        var areaLabel = new Label
        {
            Text = $"📐 Diện tích: {areaText}",
            FontSize = 12,
            TextColor = Color.FromArgb("#424242"),
            VerticalOptions = LayoutOptions.Center
        };
        Grid.SetColumn(areaLabel, 0);

        var thresholdLabel = new Label
        {
            Text = $"💧 Ngưỡng tưới: {parcel.IrrigationThreshold:F0}%",
            FontSize = 12,
            TextColor = Color.FromArgb("#1B5E20"),
            FontAttributes = FontAttributes.Bold,
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Center
        };
        Grid.SetColumn(thresholdLabel, 1);

        return new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star }
            },
            Children = { areaLabel, thresholdLabel }
        };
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

    private async Task AddParcelAsync()
    {
        var nav = Application.Current?.MainPage?.Navigation;
        if (nav != null)
        {
            await MobileThemeStyler.PushAsync(nav, new FarmParcelFormPage(_management, _gardens, null, onSaved: async () => await LoadDataAsync()));
        }
    }

    private async Task EditParcelAsync(ParcelSummary p)
    {
        var nav = Application.Current?.MainPage?.Navigation;
        if (nav != null)
        {
            await MobileThemeStyler.PushAsync(nav, new FarmParcelFormPage(_management, _gardens, p, onSaved: async () => await LoadDataAsync()));
        }
    }

    private async Task DeleteParcelAsync(ParcelSummary p)
    {
        var page = Application.Current?.MainPage;
        if (page == null) return;

        var confirm = await page.DisplayAlert("Xác nhận xóa", $"Bạn có chắc chắn muốn xóa lô '{p.Name}' không?", "Xóa", "Hủy");
        if (!confirm) return;

        try
        {
            await WorkspaceDialogs.RunWithLoadingAsync("Đang xóa lô…", async () =>
            {
                await _management.DeleteParcelAsync(p.Id);
                await LoadDataAsync();
            });
            await page.DisplayAlert("Đã xóa", "Đã xóa lô sâm thành công.", "OK");
        }
        catch (Exception ex)
        {
            await page.DisplayAlert("Thông báo", ex.Message, "Đóng");
        }
    }
}
