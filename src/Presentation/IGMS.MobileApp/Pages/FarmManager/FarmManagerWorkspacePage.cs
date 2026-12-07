using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class FarmManagerWorkspacePage : ContentPage
{
    private static readonly TimeSpan LiveReadingRefreshInterval = TimeSpan.FromSeconds(5);
    private readonly ManagementService _management;
    private readonly TelemetryHubService _telemetryHub;
    private readonly FarmManagerApi _api;
    private readonly Grid _mainContainer;
    private readonly ContentView _bodyContainer;

    private readonly FarmOverviewPage _overviewView;
    private readonly FarmGardensPage _gardensView;
    private readonly FarmParcelsPage _parcelsView;
    private readonly FarmDevicesPage _devicesView;
    private readonly FarmTelemetryPage _telemetryView;
    private readonly FarmIrrigationPage _irrigationView;
    private readonly FarmMorePage _moreView;

    private int _currentTabIndex = 0;
    private CancellationTokenSource? _liveRefreshCts;
    private bool _isPageVisible;
    private readonly List<Border> _tabBorders = [];
    private readonly List<Label> _tabLabels = [];
    private readonly List<Label> _tabIcons = [];

    public FarmManagerWorkspacePage(FarmerService farmerService, TelemetryHubService telemetryHub, NotificationHubService notificationHub)
        : this(IPlatformApplication.Current?.Services.GetRequiredService<AuthService>()
            ?? throw new InvalidOperationException("AuthService is not registered in the application services."), farmerService, telemetryHub, notificationHub)
    {
    }

    public FarmManagerWorkspacePage(AuthService authService, FarmerService farmerService, TelemetryHubService telemetryHub, NotificationHubService notificationHub)
    {
        _management = new ManagementService(farmerService);
        _telemetryHub = telemetryHub;
        _api = FarmManagerApi.Resolve(authService);
        Title = "IGMS Quản lý vùng trồng";
        MobileThemeStyler.BindThemeColor(this, BackgroundColorProperty, Color.FromArgb("#F6F9F6"), Color.FromArgb("#121812"));
        NavigationPage.SetHasNavigationBar(this, false);

        // Android: khi bàn phím mở, thu nhỏ vùng hiển thị (thay vì đẩy cả trang lên) để vẫn cuộn được tới các ô nhập phía dưới.
        if (Application.Current is { } application)
        {
            Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.Application.UseWindowSoftInputModeAdjust(
                application.On<Microsoft.Maui.Controls.PlatformConfiguration.Android>(),
                Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.WindowSoftInputModeAdjust.Resize);
        }

        _overviewView = new FarmOverviewPage(_management, _api);
        _gardensView = new FarmGardensPage(_management);
        _parcelsView = new FarmParcelsPage(_management, _api);
        _devicesView = new FarmDevicesPage(_management, _api, _telemetryHub);
        _telemetryView = new FarmTelemetryPage(_management, _telemetryHub);
        _irrigationView = new FarmIrrigationPage(_api, _telemetryHub);
        _moreView = new FarmMorePage(_api, _management, _telemetryHub, notificationHub);

        _bodyContainer = new ContentView
        {
            Content = _overviewView
        };

        // Top App Bar
        var topBar = new Border
        {
            Stroke = Colors.Transparent,
            BackgroundColor = Color.FromArgb("#1B5E20"),
            Padding = new Thickness(16, 12, 16, 12),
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
                                Text = "🌿 IGMS SMART FARM",
                                FontSize = 16,
                                FontAttributes = FontAttributes.Bold,
                                TextColor = Colors.White,
                                MaxLines = 1,
                                LineBreakMode = LineBreakMode.TailTruncation
                            },
                            new Label
                            {
                                Text = "Hệ thống Quản lý Vườn sâm Ngọc Linh",
                                FontSize = 11,
                                TextColor = Color.FromArgb("#C8E6C9"),
                                MaxLines = 1,
                                LineBreakMode = LineBreakMode.TailTruncation
                            },
                            new Label
                            {
                                Text = "Quản lý vườn & Lô canh tác",
                                FontSize = 11,
                                TextColor = Color.FromArgb("#C8E6C9"),
                                MaxLines = 1,
                                LineBreakMode = LineBreakMode.TailTruncation
                            }
                        }
                    },
                    new Border
                    {
                        Stroke = Color.FromArgb("#81C784"),
                        BackgroundColor = Color.FromArgb("#2E7D32"),
                        StrokeShape = new RoundRectangle { CornerRadius = 8 },
                        Padding = new Thickness(10, 6),
                        HorizontalOptions = LayoutOptions.End,
                        VerticalOptions = LayoutOptions.Center,
                        Content = new Label
                        {
                            Text = "⚙ Settings",
                            FontSize = 11,
                            FontAttributes = FontAttributes.Bold,
                            TextColor = Colors.White
                        },
                        GestureRecognizers =
                        {
                            new TapGestureRecognizer
                            {
                                Command = new Command(async () => await SettingsNavigation.OpenAsync(this, showNotificationSettings: false))
                            }
                        }
                    }
                }
            }
        };
        var topBarGrid = (Grid)topBar.Content!;
        topBarGrid.SetColumn(topBarGrid.Children[1], 1);

        Grid.SetColumn((BindableObject)topBar.Content!, 0);

        var bottomNav = CreateBottomNavBar();

        _mainContainer = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto }, // Header
                new RowDefinition { Height = GridLength.Star }, // Body
                new RowDefinition { Height = GridLength.Auto }  // Bottom Nav
            },
            Children =
            {
                topBar,
                _bodyContainer,
                bottomNav
            }
        };
        Grid.SetRow(topBar, 0);
        Grid.SetRow(_bodyContainer, 1);
        Grid.SetRow(bottomNav, 2);

        Content = _mainContainer;
    }

    protected override void OnDisappearing()
    {
        _isPageVisible = false;
        StopLiveRefresh();
        _telemetryView.StopAutoRefresh();
        base.OnDisappearing();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _isPageVisible = true;
        await SwitchTabAsync(_currentTabIndex);
        MobileThemeStyler.Apply(this);
    }

    private Border CreateBottomNavBar()
    {
        var grid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star }
            },
            ColumnSpacing = 2,
            Padding = new Thickness(4, 6, 4, 10)
        };

        grid.Children.Add(CreateTabItem("📊", "Tổng quan", 0));
        grid.Children.Add(CreateTabItem("🌿", "Vườn", 1));
        grid.Children.Add(CreateTabItem("🌱", "Lô", 2));
        grid.Children.Add(CreateTabItem("📡", "Thiết bị", 3));
        grid.Children.Add(CreateTabItem("🌤️", "Khí hậu", 4));
        grid.Children.Add(CreateTabItem("💧", "Tưới", 5));
        grid.Children.Add(CreateTabItem("☰", "Thêm", 6));

        var bar = new Border
        {
            Stroke = Color.FromArgb("#E0ECE0"),
            StrokeThickness = 1,
            Content = grid
        };
        MobileThemeStyler.BindThemeColor(bar, Border.BackgroundColorProperty, Colors.White, Color.FromArgb("#202920"));
        return bar;
    }

    private Border CreateTabItem(string icon, string title, int index)
    {
        var iconLabel = new Label
        {
            Text = icon,
            FontSize = 16,
            HorizontalOptions = LayoutOptions.Center
        };
        var textLabel = new Label
        {
            Text = title,
            FontSize = 9,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#757575"),
            HorizontalOptions = LayoutOptions.Center,
            LineBreakMode = LineBreakMode.TailTruncation
        };

        _tabIcons.Add(iconLabel);
        _tabLabels.Add(textLabel);

        var border = new Border
        {
            Stroke = Colors.Transparent,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            BackgroundColor = Colors.Transparent,
            Padding = new Thickness(2, 4),
            Content = new VerticalStackLayout
            {
                Spacing = 2,
                Children = { iconLabel, textLabel }
            }
        };

        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await SwitchTabAsync(index);
        border.GestureRecognizers.Add(tap);

        _tabBorders.Add(border);
        Grid.SetColumn(border, index);
        return border;
    }

    private Task SwitchTabAsync(int index) =>
        WorkspaceDialogs.RunWithLoadingAsync("Đang tải dữ liệu…", () => SwitchTabCoreAsync(index));

    private async Task SwitchTabCoreAsync(int index)
    {
        StopLiveRefresh();
        if (_currentTabIndex == 4)
            _telemetryView.StopAutoRefresh();

        _currentTabIndex = index;

        ApplyTabSelection(index);

        View? nextContent = index switch
        {
            0 => _overviewView,
            1 => _gardensView,
            2 => _parcelsView,
            3 => _devicesView,
            4 => _telemetryView,
            5 => _irrigationView,
            6 => _moreView,
            _ => null
        };
        if (nextContent is not null)
        {
            MobileThemeStyler.Apply(nextContent);
            _bodyContainer.Content = nextContent;
        }

        // Switch body content
        switch (index)
        {
            case 0:
                await _overviewView.RefreshDataAsync();
                break;
            case 1:
                await _gardensView.RefreshDataAsync();
                break;
            case 2:
                await _parcelsView.RefreshDataAsync();
                break;
            case 3:
                await _devicesView.RefreshDataAsync();
                break;
            case 4:
                await _telemetryView.RefreshDataAsync();
                _telemetryView.StartAutoRefresh();
                break;
            case 5:
                await _irrigationView.RefreshDataAsync();
                break;
            case 6:
                await _moreView.RefreshDataAsync();
                break;
        }

        if (index is 0 or 2 or 3 or 5)
            StartLiveRefresh(index);
    }

    private void StartLiveRefresh(int tabIndex)
    {
        if (!_isPageVisible || _liveRefreshCts is not null) return;
        _liveRefreshCts = new CancellationTokenSource();
        _ = RefreshLiveDataAsync(tabIndex, _liveRefreshCts.Token);
    }

    private void StopLiveRefresh()
    {
        _liveRefreshCts?.Cancel();
        _liveRefreshCts?.Dispose();
        _liveRefreshCts = null;
    }

    private async Task RefreshLiveDataAsync(int tabIndex, CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                await Task.Delay(LiveReadingRefreshInterval, cancellationToken);
                if (!_isPageVisible || _currentTabIndex != tabIndex) return;
                if (tabIndex == 0)
                    await _overviewView.RefreshDataAsync(showRefreshIndicator: false);
                else if (tabIndex == 2)
                    await _parcelsView.RefreshConnectivityAsync();
                else if (tabIndex == 3)
                    await _devicesView.RefreshConnectivityAsync();
                else if (tabIndex == 5)
                    await _irrigationView.RefreshLiveReadingsAsync();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The selected page is no longer visible.
        }
    }

    private void ApplyTabSelection(int selectedIndex)
    {
        for (var i = 0; i < _tabBorders.Count; i++)
        {
            var selected = i == selectedIndex;
            MobileThemeStyler.BindThemeColor(
                _tabBorders[i], Border.BackgroundColorProperty,
                selected ? Color.FromArgb("#E8F5E9") : Colors.Transparent,
                selected ? Color.FromArgb("#2B412D") : Colors.Transparent);
            MobileThemeStyler.BindThemeColor(
                _tabLabels[i], Label.TextColorProperty,
                selected ? Color.FromArgb("#1B5E20") : Color.FromArgb("#757575"),
                selected ? Color.FromArgb("#A5D6A7") : Color.FromArgb("#AAB8AB"));
        }
    }

    private async Task LogoutAsync()
    {
        var confirm = await DisplayAlert("Đăng xuất", "Bạn có chắc chắn muốn đăng xuất khỏi phiên làm việc không?", "Đăng xuất", "Hủy");
        if (!confirm) return;

        var authService = IPlatformApplication.Current?.Services.GetService<AuthService>();
        var farmerService = IPlatformApplication.Current?.Services.GetService<FarmerService>();
        if (authService is not null && farmerService is not null)
            await MobileNavigation.ShowLoginAsync(authService, farmerService, _telemetryHub);
    }
}
