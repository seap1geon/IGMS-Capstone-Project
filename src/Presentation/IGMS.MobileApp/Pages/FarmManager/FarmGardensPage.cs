using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class FarmGardensPage : ContentView
{
    private readonly ManagementService _management;
    private readonly RefreshView _refreshView;
    private readonly VerticalStackLayout _listContainer;
    private readonly Label _totalGardensLabel;
    private readonly Label _totalAreaLabel;
    private readonly Label _totalParcelsLabel;
    private bool _isNavigating = false;

    public FarmGardensPage(ManagementService management)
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
                            Text = "Hệ Thống Vườn Sâm",
                            FontSize = 22,
                            FontAttributes = FontAttributes.Bold,
                            TextColor = Color.FromArgb("#1B5E20")
                        },
                        new Label
                        {
                            Text = "Quản lý & Giám sát phân khu sâm Ngọc Linh",
                            FontSize = 12,
                            TextColor = Color.FromArgb("#556B58")
                        }
                    }
                },
                new Button
                {
                    Text = "+ Thêm Vườn",
                    FontSize = 12,
                    FontAttributes = FontAttributes.Bold,
                    BackgroundColor = Color.FromArgb("#2E7D32"),
                    TextColor = Colors.White,
                    CornerRadius = 10,
                    HeightRequest = 38,
                    Padding = new Thickness(14, 0),
                    HorizontalOptions = LayoutOptions.End,
                    VerticalOptions = LayoutOptions.Center,
                    Command = new Command(async () => await AddGardenAsync())
                }
            }
        };

        // KPI Overview Cards
        _totalGardensLabel = new Label { Text = "--", FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#2E7D32"), HorizontalOptions = LayoutOptions.Center };
        _totalAreaLabel = new Label { Text = "--", FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#2E7D32"), HorizontalOptions = LayoutOptions.Center };
        _totalParcelsLabel = new Label { Text = "--", FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#2E7D32"), HorizontalOptions = LayoutOptions.Center };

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
                CreateKpiCard("🌿 Vườn sâm", _totalGardensLabel, 0),
                CreateKpiCard("📐 Diện tích (m²)", _totalAreaLabel, 1),
                CreateKpiCard("🌱 Lô sâm", _totalParcelsLabel, 2)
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
            var gardens = await _management.GetGardensAsync();
            _listContainer.Children.Clear();

            _totalGardensLabel.Text = gardens.Count.ToString();
            _totalAreaLabel.Text = gardens.Sum(g => g.TotalParcelAreaSquareMeters).ToString("N0");
            _totalParcelsLabel.Text = gardens.Sum(g => g.ParcelCount).ToString();

            if (gardens.Count == 0)
            {
                _listContainer.Children.Add(new Border
                {
                    Stroke = Color.FromArgb("#E0E0E0"),
                    StrokeShape = new RoundRectangle { CornerRadius = 14 },
                    BackgroundColor = Colors.White,
                    Padding = 24,
                    Content = new Label
                    {
                        Text = "Chưa có dữ liệu vườn sâm. Nhấn '+ Thêm Vườn' để khởi tạo vườn mới.",
                        HorizontalOptions = LayoutOptions.Center,
                        TextColor = Colors.Gray
                    }
                });
                return;
            }

            foreach (var garden in gardens)
            {
                _listContainer.Children.Add(CreateGardenCard(garden));
            }
        }
        catch (Exception ex)
        {
            _listContainer.Children.Clear();
            _listContainer.Children.Add(new Label
            {
                Text = $"Lỗi tải dữ liệu: {ex.Message}",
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

    private Border CreateGardenCard(GardenSummary garden)
    {
        var elevationText = garden.ElevationMeters.HasValue
            ? $"⛰️ Độ cao: {garden.ElevationMeters:N0} m (Rừng nguyên sinh)"
            : "⛰️ Độ cao: Đang cập nhật";

        var cardBorder = new Border
        {
            Stroke = Color.FromArgb("#D0E7D2"),
            StrokeThickness = 1.2,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            BackgroundColor = Colors.White,
            Padding = new Thickness(18, 16)
        };

        var parcelBadge = new Border
        {
            Stroke = Colors.Transparent,
            BackgroundColor = Color.FromArgb("#E8F5E9"),
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            Padding = new Thickness(10, 5),
            HorizontalOptions = LayoutOptions.End,
            Content = new Label
            {
                Text = $"👉 {garden.ParcelCount} Lô Canh Tác",
                FontSize = 11,
                FontAttributes = FontAttributes.Bold,
                TextColor = Color.FromArgb("#2E7D32")
            }
        };

        var parcelTap = new TapGestureRecognizer();
        parcelTap.Tapped += async (_, _) => await OpenGardenDetailAsync(garden);
        parcelBadge.GestureRecognizers.Add(parcelTap);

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
                        new VerticalStackLayout
                        {
                            Spacing = 2,
                            Children =
                            {
                                new Label
                                {
                                    Text = garden.Name,
                                    FontSize = 18,
                                    FontAttributes = FontAttributes.Bold,
                                    TextColor = Color.FromArgb("#1B5E20")
                                },
                                new Label
                                {
                                    Text = $"📍 {garden.Location ?? "Chưa xác định vị trí"}",
                                    FontSize = 12,
                                    TextColor = Color.FromArgb("#556B58")
                                }
                            }
                        },
                        parcelBadge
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
                            Text = elevationText,
                            FontSize = 12,
                            TextColor = Color.FromArgb("#2E7D32"),
                            FontAttributes = FontAttributes.Bold,
                            VerticalOptions = LayoutOptions.Center
                        },
                        new Label
                        {
                            Text = $"Tổng: {garden.TotalParcelAreaSquareMeters:N0} m²",
                            FontSize = 12,
                            TextColor = Color.FromArgb("#616161"),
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
                            Text = "🔍 Xem Chi Tiết & Lô Sâm",
                            FontSize = 11,
                            FontAttributes = FontAttributes.Bold,
                            BackgroundColor = Color.FromArgb("#E8F5E9"),
                            TextColor = Color.FromArgb("#1B5E20"),
                            CornerRadius = 8,
                            HeightRequest = 34,
                            Command = new Command(async () => await OpenGardenDetailAsync(garden))
                        },
                        CreateMiniBtn("✏️ Sửa", Color.FromArgb("#2E7D32"), async () => await EditGardenAsync(garden), 1),
                        CreateMiniBtn("🗑️ Xóa", Color.FromArgb("#C62828"), async () => await DeleteGardenAsync(garden), 2)
                    }
                }
            }
        };

        var cardTap = new TapGestureRecognizer();
        cardTap.Tapped += async (_, _) => await OpenGardenDetailAsync(garden);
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

    private async Task OpenGardenDetailAsync(GardenSummary garden)
    {
        if (_isNavigating) return;
        _isNavigating = true;
        try
        {
            var nav = Application.Current?.MainPage?.Navigation;
            if (nav != null)
            {
                await nav.PushAsync(new FarmGardenDetailPage(_management, garden));
            }
        }
        finally
        {
            await Task.Delay(500);
            _isNavigating = false;
        }
    }

    private async Task AddGardenAsync()
    {
        var page = Application.Current?.MainPage;
        if (page == null) return;

        var name = await page.DisplayPromptAsync("Thêm vườn sâm", "Tên vườn sâm (VD: Vườn Trà Linh Số 3):");
        if (string.IsNullOrWhiteSpace(name)) return;

        var location = await page.DisplayPromptAsync("Thêm vườn sâm", "Vị trí địa lý (VD: Nam Trà My, Quảng Nam):");
        var elevationStr = await page.DisplayPromptAsync("Thêm vườn sâm", "Độ cao so với mực nước biển (mét):", initialValue: "1800", keyboard: Keyboard.Numeric);
        double.TryParse(elevationStr, out var elevation);

        try
        {
            await _management.CreateGardenAsync(new GardenUpsertDto
            {
                Name = name.Trim(),
                Location = location?.Trim(),
                ElevationMeters = elevation > 0 ? elevation : 1800,
                Description = "Khu bảo tồn và trồng sâm Ngọc Linh chuẩn hữu cơ dưới tán rừng"
            });
            await page.DisplayAlert("Thành công", "Đã khởi tạo vườn sâm mới thành công.", "OK");
            await LoadDataAsync();
        }
        catch (Exception ex)
        {
            await page.DisplayAlert("Thông báo", ex.Message, "Đóng");
        }
    }

    private async Task EditGardenAsync(GardenSummary garden)
    {
        var page = Application.Current?.MainPage;
        if (page == null) return;

        var newName = await page.DisplayPromptAsync("Chỉnh sửa vườn", "Tên vườn sâm:", initialValue: garden.Name);
        if (string.IsNullOrWhiteSpace(newName)) return;

        var newLoc = await page.DisplayPromptAsync("Chỉnh sửa vườn", "Vị trí địa lý:", initialValue: garden.Location);
        var newElevStr = await page.DisplayPromptAsync("Chỉnh sửa vườn", "Độ cao (m):", initialValue: garden.ElevationMeters?.ToString() ?? "1800", keyboard: Keyboard.Numeric);
        double.TryParse(newElevStr, out var newElev);

        try
        {
            await _management.UpdateGardenAsync(garden.Id, new GardenUpsertDto
            {
                Name = newName.Trim(),
                Location = newLoc?.Trim(),
                ElevationMeters = newElev > 0 ? newElev : garden.ElevationMeters,
                Description = garden.Description
            });
            await page.DisplayAlert("Thành công", "Đã cập nhật thông tin vườn sâm.", "OK");
            await LoadDataAsync();
        }
        catch (Exception ex)
        {
            await page.DisplayAlert("Thông báo", ex.Message, "Đóng");
        }
    }

    private async Task DeleteGardenAsync(GardenSummary garden)
    {
        var page = Application.Current?.MainPage;
        if (page == null) return;

        var confirm = await page.DisplayAlert("Xác nhận xóa", $"Bạn có chắc chắn muốn xóa vườn '{garden.Name}' cùng toàn bộ lô sâm liên quan?", "Xóa", "Hủy");
        if (!confirm) return;

        try
        {
            await _management.DeleteGardenAsync(garden.Id);
            await page.DisplayAlert("Đã xóa", "Đã xóa vườn sâm thành công.", "OK");
            await LoadDataAsync();
        }
        catch (Exception ex)
        {
            await page.DisplayAlert("Thông báo", ex.Message, "Đóng");
        }
    }
}
