using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class FarmParcelsPage : ContentView
{
    private readonly ManagementService _management;
    private readonly RefreshView _refreshView;
    private readonly VerticalStackLayout _listContainer;
    private readonly Picker _gardenFilterPicker;
    private List<ParcelSummary> _allParcels = [];
    private List<GardenSummary> _gardens = [];
    private bool _isNavigating = false;

    public FarmParcelsPage(ManagementService management)
    {
        _management = management;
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

        var addBtn = new Button
        {
            Text = "+ Thêm Lô Sâm",
            FontSize = 12,
            FontAttributes = FontAttributes.Bold,
            BackgroundColor = Color.FromArgb("#2E7D32"),
            TextColor = Colors.White,
            CornerRadius = 10,
            HeightRequest = 38,
            Padding = new Thickness(14, 0),
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Center,
            Command = new Command(async () => await AddParcelAsync())
        };
        Grid.SetColumn(addBtn, 1);

        var header = new Grid
        {
            Padding = new Thickness(20, 16, 20, 8),
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto }
            },
            Children = { titleStack, addBtn }
        };

        _gardenFilterPicker = new Picker
        {
            Title = "Lọc hiển thị theo vườn sâm",
            TextColor = Color.FromArgb("#1B5E20"),
            TitleColor = Colors.Gray,
            BackgroundColor = Colors.White
        };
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

        _listContainer = new VerticalStackLayout { Spacing = 16, Padding = new Thickness(20, 0, 20, 24) };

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
            _allParcels = await _management.GetParcelsAsync();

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
                var isOnline = string.Equals(dev.Status, "Active", StringComparison.OrdinalIgnoreCase);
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
                                Text = $"🔌 {dev.DeviceCode}  ({dev.DeviceType ?? "SensorNode"})",
                                FontSize = 12,
                                FontAttributes = FontAttributes.Bold,
                                TextColor = Color.FromArgb("#1B5E20"),
                                VerticalOptions = LayoutOptions.Center
                            },
                            new Label
                            {
                                Text = isOnline ? "● Hoạt động" : "○ Ngoại tuyến",
                                FontSize = 11,
                                FontAttributes = FontAttributes.Bold,
                                TextColor = isOnline ? Color.FromArgb("#2E7D32") : Color.FromArgb("#C62828"),
                                HorizontalOptions = LayoutOptions.End,
                                VerticalOptions = LayoutOptions.Center
                            }
                        }
                    }
                };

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
                    CreateParcelMetricsGrid(parcel),
                    new BoxView { HeightRequest = 1, Color = Color.FromArgb("#F0F4F0") },
                    devicesStack,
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
                            CreateActionButton("✏️ Sửa Lô Sâm", Color.FromArgb("#2E7D32"), async () => await EditParcelAsync(parcel), 0),
                            CreateActionButton("🗑️ Xóa Lô Sâm", Color.FromArgb("#C62828"), async () => await DeleteParcelAsync(parcel), 1)
                        }
                    }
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
                await nav.PushAsync(new FarmDeviceDetailPage(_management, device));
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
            await nav.PushAsync(new FarmParcelFormPage(_management, _gardens, null, onSaved: async () => await LoadDataAsync()));
        }
    }

    private async Task EditParcelAsync(ParcelSummary p)
    {
        var nav = Application.Current?.MainPage?.Navigation;
        if (nav != null)
        {
            await nav.PushAsync(new FarmParcelFormPage(_management, _gardens, p, onSaved: async () => await LoadDataAsync()));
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
            await _management.DeleteParcelAsync(p.Id);
            await page.DisplayAlert("Đã xóa", "Đã xóa lô sâm thành công.", "OK");
            await LoadDataAsync();
        }
        catch (Exception ex)
        {
            await page.DisplayAlert("Thông báo", ex.Message, "Đóng");
        }
    }
}
