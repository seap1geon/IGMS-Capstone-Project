using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

/// <summary>Tab "Thêm" của FarmManager: các chức năng còn lại của web gom thành danh sách.</summary>
public sealed class FarmMorePage : ContentView
{
    private readonly FarmManagerApi _api;
    private readonly ManagementService _management;
    private readonly TelemetryHubService _telemetryHub;
    private readonly NotificationHubService _notificationHub;
    private readonly Label _unreadBadge = new() { FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = Colors.White };
    private readonly Border _unreadChip;
    private readonly Label _serverLabel = ManagerUi.Caption("", 12);

    public FarmMorePage(FarmManagerApi api, ManagementService management, TelemetryHubService telemetryHub, NotificationHubService notificationHub)
    {
        _api = api;
        _management = management;
        _telemetryHub = telemetryHub;
        _notificationHub = notificationHub;
        BackgroundColor = ManagerUi.PageBackground;

        _unreadChip = new Border
        {
            Stroke = Colors.Transparent,
            BackgroundColor = ManagerUi.Danger,
            StrokeShape = new RoundRectangle { CornerRadius = 999 },
            Padding = new Thickness(8, 2),
            IsVisible = false,
            VerticalOptions = LayoutOptions.Center,
            Content = _unreadBadge
        };

        var list = new VerticalStackLayout
        {
            Spacing = 10,
            Padding = new Thickness(16, 14, 16, 24),
            Children =
            {
                ManagerUi.SectionLabel("Theo dõi"),
                Item("Cảnh báo và thông báo", "Thông báo của các vườn, cảnh báo theo lô, xác nhận đã xử lý.",
                    () => ManagerUi.PushAsync(new FarmAlertsPage(_api, _notificationHub)), _unreadChip),
                Item("Báo cáo vi khí hậu", "Độ ẩm đất, nhiệt độ, tưới và cảnh báo theo vườn, lô và kỳ báo cáo.",
                    () => ManagerUi.PushAsync(new FarmReportsPage(_api))),
                Item("Số đo trực tiếp", "Số đo mới nhất của từng thiết bị, tự làm mới.",
                    () => ManagerUi.PushAsync(new FarmTelemetryHostPage(_management, _telemetryHub))),
                ManagerUi.SectionLabel("Quản lý"),
                Item("Bệnh hại theo lô", "Ghi nhận bệnh, đánh dấu đã xử lý; bệnh rễ/củ tự đổi quy tắc tưới.",
                    () => ManagerUi.PushAsync(new FarmDiseasePage(_api))),
                Item("Nhân sự và phân công lô", "Farmer của vườn, mời tài khoản mới, giao lô cho Farmer.",
                    () => ManagerUi.PushAsync(new FarmStaffPage(_api))),
                ManagerUi.SectionLabel("Ứng dụng"),
                Item("Máy chủ API và tài khoản", "Đổi địa chỉ WebApi (local hoặc cloud), xem tài khoản đang đăng nhập.",
                    () => ManagerUi.PushAsync(new FarmSettingsPage(_api))),
                _serverLabel
            }
        };

        Content = new ScrollView { Content = list };
    }

    public async Task RefreshDataAsync()
    {
        _serverLabel.Text = $"Đang dùng máy chủ: {_api.BaseAddress}";
        try
        {
            var unread = await _api.GetUnreadNotificationCountAsync();
            _unreadBadge.Text = unread > 99 ? "99+" : unread.ToString();
            _unreadChip.IsVisible = unread > 0;
        }
        catch
        {
            _unreadChip.IsVisible = false;
        }
    }

    private static View Item(string title, string description, Func<Task> open, View? trailing = null)
    {
        var grid = new Grid
        {
            ColumnSpacing = 10,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto) }
        };
        grid.Add(new VerticalStackLayout
        {
            Spacing = 2,
            Children = { ManagerUi.Title(title, 14.5), ManagerUi.Caption(description, 12) }
        }, 0, 0);
        if (trailing != null) grid.Add(trailing, 1, 0);
        grid.Add(new Label { Text = "›", FontSize = 22, TextColor = ManagerUi.Muted, VerticalOptions = LayoutOptions.Center }, 2, 0);

        var card = ManagerUi.Card(grid, 14);
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) =>
        {
            try { await open(); }
            catch (Exception exception) { await ManagerUi.ShowErrorAsync(exception); }
        };
        card.GestureRecognizers.Add(tap);
        return card;
    }
}

/// <summary>Bọc tab số đo trực tiếp thành trang con, bật tự làm mới khi đang mở.</summary>
public sealed class FarmTelemetryHostPage : ContentPage
{
    private readonly FarmTelemetryPage _telemetry;

    public FarmTelemetryHostPage(ManagementService management, TelemetryHubService telemetryHub)
    {
        Title = "Số đo trực tiếp";
        BackgroundColor = ManagerUi.PageBackground;
        _telemetry = new FarmTelemetryPage(management, telemetryHub);

        var back = ManagerUi.SecondaryBtn("‹ Quay lại", () => Navigation.PopAsync());
        back.HorizontalOptions = LayoutOptions.Start;
        var root = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) },
            Padding = new Thickness(0, 8, 0, 0)
        };
        root.Add(new ContentView { Padding = new Thickness(16, 0, 16, 6), Content = back }, 0, 0);
        root.Add(_telemetry, 0, 1);
        Content = root;
        NavigationPage.SetHasNavigationBar(this, false);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _telemetry.StartAutoRefresh();
        await _telemetry.RefreshDataAsync();
    }

    protected override void OnDisappearing()
    {
        _telemetry.StopAutoRefresh();
        base.OnDisappearing();
    }
}
