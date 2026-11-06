using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class AdminOverviewPage : ContentPage
{
    private readonly ManagementService _management;
    private readonly Label _gardenCount = MetricValue();
    private readonly Label _deviceCount = MetricValue();
    private readonly Label _onlineCount = MetricValue();
    private readonly Label _readingCount = MetricValue();
    private readonly Label _status = new() { TextColor = Color.FromArgb("#66756B"), FontSize = 13 };
    private readonly RefreshView _refreshView;

    public AdminOverviewPage(ManagementService management)
    {
        _management = management;
        Title = "Tổng quan";
        BackgroundColor = Color.FromArgb("#F6F9F6");

        var header = new VerticalStackLayout
        {
            Spacing = 3,
            Children =
            {
                new Label { Text = "BẢNG ĐIỀU KHIỂN", FontSize = 11, FontAttributes = FontAttributes.Bold, CharacterSpacing = 1, TextColor = Color.FromArgb("#2E7D32") },
                new Label { Text = "Tổng quan hệ thống", FontSize = 24, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20") },
                _status
            }
        };

        var hero = new Border
        {
            Stroke = Color.FromArgb("#1B5E20"),
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            BackgroundColor = Color.FromArgb("#1B5E20"),
            Padding = 16,
            Content = new VerticalStackLayout
            {
                Spacing = 4,
                Children =
                {
                    new Label { Text = "🌿 IGMS SMART FARM", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                    new Label { Text = "Tình hình vận hành các vườn, thiết bị và dữ liệu cảm biến.", FontSize = 13, TextColor = Color.FromArgb("#D8EAD9") }
                }
            }
        };

        var gardenCard = MetricCard("🌱  VƯỜN ĐANG QUẢN LÝ", _gardenCount);
        var deviceCard = MetricCard("📡  THIẾT BỊ", _deviceCount);
        var onlineCard = MetricCard("●  ĐANG HOẠT ĐỘNG", _onlineCount);
        var readingCard = MetricCard("◉  DỮ LIỆU MỚI NHẤT", _readingCount);
        var metrics = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
            ColumnSpacing = 12,
            RowSpacing = 12,
            Children = { gardenCard, deviceCard, onlineCard, readingCard }
        };
        metrics.SetColumn(deviceCard, 1);
        metrics.SetRow(onlineCard, 1);
        metrics.SetRow(readingCard, 1);
        metrics.SetColumn(readingCard, 1);

        var content = new VerticalStackLayout
        {
            Padding = new Thickness(20, 18, 20, 28),
            Spacing = 16,
            Children =
            {
                header,
                hero,
                new Label { Text = "VẬN HÀNH", FontSize = 12, FontAttributes = FontAttributes.Bold, CharacterSpacing = .8, TextColor = Color.FromArgb("#66756B") },
                metrics,
                new Border
                {
                    Stroke = Color.FromArgb("#E0ECE0"),
                    StrokeShape = new RoundRectangle { CornerRadius = 14 },
                    BackgroundColor = Colors.White,
                    Padding = 15,
                    Content = new VerticalStackLayout
                    {
                        Spacing = 5,
                        Children =
                        {
                            new Label { Text = "TỔNG QUAN TRỰC TIẾP", FontSize = 11, FontAttributes = FontAttributes.Bold, CharacterSpacing = .7, TextColor = Color.FromArgb("#66756B") },
                            new Label { Text = "Kéo xuống để cập nhật số liệu hệ thống.", FontSize = 13, TextColor = Color.FromArgb("#66756B") }
                        }
                    }
                }
            }
        };

        _refreshView = new RefreshView
        {
            RefreshColor = Color.FromArgb("#2E7D32"),
            Content = new ScrollView { Content = content }
        };
        _refreshView.Refreshing += async (_, _) => await LoadAsync();
        Content = _refreshView;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        _refreshView.IsRefreshing = true;
        _status.Text = "Đang tải dữ liệu hệ thống…";
        try
        {
            var gardens = await _management.GetGardensAsync();
            var devices = await _management.GetDevicesAsync();
            var readings = await _management.GetLatestTelemetryAsync();

            _gardenCount.Text = gardens.Count.ToString();
            _deviceCount.Text = devices.Count.ToString();
            _onlineCount.Text = devices.Count(d => string.Equals(d.Status, "Active", StringComparison.OrdinalIgnoreCase) || string.Equals(d.Status, "Online", StringComparison.OrdinalIgnoreCase)).ToString();
            _readingCount.Text = readings.Count.ToString();
            _status.Text = $"Cập nhật lúc {DateTime.Now:HH:mm}";
        }
        catch (Exception)
        {
            _status.Text = "Không thể tải dữ liệu. Kiểm tra kết nối rồi thử lại.";
        }
        finally
        {
            _refreshView.IsRefreshing = false;
        }
    }

    private static Label MetricValue() => new()
    {
        Text = "—",
        FontSize = 26,
        FontAttributes = FontAttributes.Bold,
        TextColor = Color.FromArgb("#1B5E20")
    };

    private static Border MetricCard(string title, Label value) => new()
    {
        Stroke = Color.FromArgb("#E0ECE0"),
        StrokeShape = new RoundRectangle { CornerRadius = 14 },
        BackgroundColor = Colors.White,
        Padding = 14,
        Content = new VerticalStackLayout
        {
            Spacing = 7,
            Children =
            {
                new Label { Text = title, FontSize = 10, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#66756B") },
                value
            }
        }
    };
}
