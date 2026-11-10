using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class FarmIrrigationPage : ContentView
{
    private readonly ManagementService _management;
    private readonly RefreshView _refreshView;
    private readonly VerticalStackLayout _listContainer;
    private readonly Label _autoStatusLabel;

    public FarmIrrigationPage(ManagementService management)
    {
        _management = management;
        BackgroundColor = Color.FromArgb("#F6F9F6");

        var header = new VerticalStackLayout
        {
            Padding = new Thickness(20, 16, 20, 6),
            Spacing = 2,
            Children =
            {
                new Label
                {
                    Text = "Hệ Thống Tưới Thông Minh",
                    FontSize = 22,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = Color.FromArgb("#1B5E20")
                },
                new Label
                {
                    Text = "Điều khiển van điện từ tưới phun sương / nhỏ giọt qua MQTT",
                    FontSize = 12,
                    TextColor = Color.FromArgb("#556B58")
                }
            }
        };

        _autoStatusLabel = new Label
        {
            Text = "Tự động kích hoạt khi độ ẩm đất mùn giảm xuống dưới ngưỡng cài đặt",
            FontSize = 11,
            TextColor = Color.FromArgb("#2E7D32"),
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
                    Children = { header, _autoStatusLabel, _listContainer }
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
            var parcels = await _management.GetParcelsAsync();
            _listContainer.Children.Clear();

            if (parcels.Count == 0)
            {
                _listContainer.Children.Add(new Border
                {
                    Stroke = Color.FromArgb("#E0E0E0"),
                    StrokeShape = new RoundRectangle { CornerRadius = 14 },
                    BackgroundColor = Colors.White,
                    Padding = 24,
                    Content = new Label
                    {
                        Text = "Chưa có dữ liệu lô sâm để cấu hình tưới.",
                        HorizontalOptions = LayoutOptions.Center,
                        TextColor = Colors.Gray
                    }
                });
                return;
            }

            foreach (var parcel in parcels)
            {
                _listContainer.Children.Add(CreateIrrigationCard(parcel));
            }
        }
        catch (Exception ex)
        {
            _listContainer.Children.Clear();
            _listContainer.Children.Add(new Label
            {
                Text = $"Lỗi tải dữ liệu tưới: {ex.Message}",
                TextColor = Color.FromArgb("#C62828"),
                Padding = 20
            });
        }
        finally
        {
            _refreshView.IsRefreshing = false;
        }
    }

    private Border CreateIrrigationCard(ParcelSummary parcel)
    {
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
                            new VerticalStackLayout
                            {
                                Spacing = 2,
                                Children =
                                {
                                    new Label
                                    {
                                        Text = parcel.Name,
                                        FontSize = 16,
                                        FontAttributes = FontAttributes.Bold,
                                        TextColor = Color.FromArgb("#1B5E20")
                                    },
                                    new Label
                                    {
                                        Text = $"🌿 {parcel.GardenName} · {parcel.AreaSquareMeters?.ToString("N0") ?? "--"} m²",
                                        FontSize = 12,
                                        TextColor = Color.FromArgb("#556B58")
                                    }
                                }
                            },
                            new Border
                            {
                                Stroke = Colors.Transparent,
                                BackgroundColor = Color.FromArgb("#E8F5E9"),
                                StrokeShape = new RoundRectangle { CornerRadius = 8 },
                                Padding = new Thickness(10, 4),
                                HorizontalOptions = LayoutOptions.End,
                                Content = new Label
                                {
                                    Text = $"💧 Ngưỡng: {parcel.IrrigationThreshold:F0}%",
                                    FontSize = 11,
                                    FontAttributes = FontAttributes.Bold,
                                    TextColor = Color.FromArgb("#2E7D32")
                                }
                            }
                        }
                    },
                    new BoxView { HeightRequest = 1, Color = Color.FromArgb("#F0F4F0") },
                    new Label
                    {
                        Text = "⚡ Kích hoạt van tưới sâm thủ công:",
                        FontSize = 11,
                        FontAttributes = FontAttributes.Bold,
                        TextColor = Color.FromArgb("#2E7D32")
                    },
                    new Grid
                    {
                        ColumnDefinitions =
                        {
                            new ColumnDefinition { Width = GridLength.Star },
                            new ColumnDefinition { Width = GridLength.Star },
                            new ColumnDefinition { Width = GridLength.Star },
                            new ColumnDefinition { Width = GridLength.Star }
                        },
                        ColumnSpacing = 6,
                        Children =
                        {
                            CreateIrrigateButton(parcel, 5, 0),
                            CreateIrrigateButton(parcel, 10, 1),
                            CreateIrrigateButton(parcel, 15, 2),
                            CreateIrrigateButton(parcel, 30, 3)
                        }
                    }
                }
            }
        };
    }

    private Button CreateIrrigateButton(ParcelSummary parcel, int minutes, int col)
    {
        var btn = new Button
        {
            Text = $"{minutes}p",
            FontSize = 12,
            FontAttributes = FontAttributes.Bold,
            BackgroundColor = Color.FromArgb("#E8F5E9"),
            TextColor = Color.FromArgb("#1B5E20"),
            BorderColor = Color.FromArgb("#81C784"),
            BorderWidth = 1,
            CornerRadius = 8,
            HeightRequest = 36,
            Command = new Command(async () => await ConfirmAndIrrigateAsync(parcel, minutes))
        };
        Grid.SetColumn(btn, col);
        return btn;
    }

    private async Task ConfirmAndIrrigateAsync(ParcelSummary parcel, int minutes)
    {
        var page = Application.Current?.MainPage;
        if (page == null) return;

        var confirm = await page.DisplayAlert("Xác nhận tưới sâm", $"Kích hoạt tưới phun sương cho lô '{parcel.Name}' trong {minutes} phút?", "Tưới Ngay", "Hủy");
        if (!confirm) return;

        try
        {
            await _management.TriggerIrrigationAsync(parcel.Id, minutes);
            await page.DisplayAlert("Lệnh thành công", $"Đã gửi tín hiệu MQTT mở van tưới {minutes} phút cho lô '{parcel.Name}'.", "OK");
        }
        catch (Exception ex)
        {
            await page.DisplayAlert("Thông báo", ex.Message, "Đóng");
        }
    }
}
