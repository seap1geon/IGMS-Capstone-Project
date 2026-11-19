using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class FarmManagerWorkspacePage : ContentPage
{
    private readonly ManagementService _management;
    private readonly TelemetryHubService _telemetryHub;
    private readonly Grid _mainContainer;
    private readonly ContentView _bodyContainer;

    private readonly FarmGardensPage _gardensView;
    private readonly FarmParcelsPage _parcelsView;
    private readonly FarmDevicesPage _devicesView;
    private readonly FarmTelemetryPage _telemetryView;
    private readonly FarmIrrigationPage _irrigationView;

    private int _currentTabIndex = 0;
    private readonly List<Border> _tabBorders = [];
    private readonly List<Label> _tabLabels = [];
    private readonly List<Label> _tabIcons = [];

    public FarmManagerWorkspacePage(FarmerService farmerService, TelemetryHubService telemetryHub)
    {
        _management = new ManagementService(farmerService);
        _telemetryHub = telemetryHub;
        Title = "IGMS Farm Manager";
        BackgroundColor = Color.FromArgb("#F6F9F6");
        NavigationPage.SetHasNavigationBar(this, false);

        _gardensView = new FarmGardensPage(_management);
        _parcelsView = new FarmParcelsPage(_management);
        _devicesView = new FarmDevicesPage(_management);
        _telemetryView = new FarmTelemetryPage(_management, _telemetryHub);
        _irrigationView = new FarmIrrigationPage(_management);

        _bodyContainer = new ContentView
        {
            Content = _gardensView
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
                                TextColor = Colors.White
                            },
                            new Label
                            {
                                Text = "Hệ thống Quản lý Vườn sâm Ngọc Linh",
                                FontSize = 11,
                                TextColor = Color.FromArgb("#C8E6C9")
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
                            Text = "🚪 Đăng xuất",
                            FontSize = 11,
                            FontAttributes = FontAttributes.Bold,
                            TextColor = Colors.White
                        },
                        GestureRecognizers =
                        {
                            new TapGestureRecognizer
                            {
                                Command = new Command(async () => await LogoutAsync())
                            }
                        }
                    }
                }
            }
        };

        // Bottom Navigation Bar
        var bottomNav = CreateBottomNavBar();

        _mainContainer = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto }, // Top Bar
                new RowDefinition { Height = GridLength.Star }, // Body View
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
        _telemetryView.StopAutoRefresh();
        base.OnDisappearing();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await SwitchTabAsync(_currentTabIndex);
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
                new ColumnDefinition { Width = GridLength.Star }
            },
            ColumnSpacing = 4,
            Padding = new Thickness(8, 8, 8, 12)
        };

        grid.Children.Add(CreateTabItem("🌿", "Vườn sâm", 0));
        grid.Children.Add(CreateTabItem("🌱", "Lô sâm", 1));
        grid.Children.Add(CreateTabItem("📡", "Thiết bị", 2));
        grid.Children.Add(CreateTabItem("🌤️", "Vi khí hậu", 3));
        grid.Children.Add(CreateTabItem("💧", "Tưới", 4));

        return new Border
        {
            Stroke = Color.FromArgb("#E0ECE0"),
            StrokeThickness = 1,
            BackgroundColor = Colors.White,
            Content = grid
        };
    }

    private Border CreateTabItem(string icon, string title, int index)
    {
        var iconLabel = new Label
        {
            Text = icon,
            FontSize = 18,
            HorizontalOptions = LayoutOptions.Center
        };
        var textLabel = new Label
        {
            Text = title,
            FontSize = 10,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#757575"),
            HorizontalOptions = LayoutOptions.Center
        };

        _tabIcons.Add(iconLabel);
        _tabLabels.Add(textLabel);

        var border = new Border
        {
            Stroke = Colors.Transparent,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            BackgroundColor = Colors.Transparent,
            Padding = new Thickness(4, 6),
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

    private async Task SwitchTabAsync(int index)
    {
        if (_currentTabIndex == 3)
            _telemetryView.StopAutoRefresh();

        _currentTabIndex = index;

        // Update tab bar UI
        for (int i = 0; i < _tabBorders.Count; i++)
        {
            var isSelected = (i == index);
            _tabBorders[i].BackgroundColor = isSelected ? Color.FromArgb("#E8F5E9") : Colors.Transparent;
            _tabLabels[i].TextColor = isSelected ? Color.FromArgb("#1B5E20") : Color.FromArgb("#757575");
        }

        // Switch body content
        switch (index)
        {
            case 0:
                _bodyContainer.Content = _gardensView;
                await _gardensView.RefreshDataAsync();
                break;
            case 1:
                _bodyContainer.Content = _parcelsView;
                await _parcelsView.RefreshDataAsync();
                break;
            case 2:
                _bodyContainer.Content = _devicesView;
                await _devicesView.RefreshDataAsync();
                break;
            case 3:
                _bodyContainer.Content = _telemetryView;
                await _telemetryView.RefreshDataAsync();
                _telemetryView.StartAutoRefresh();
                break;
            case 4:
                _bodyContainer.Content = _irrigationView;
                await _irrigationView.RefreshDataAsync();
                break;
        }
    }

    private async Task LogoutAsync()
    {
        var confirm = await DisplayAlert("Đăng xuất", "Bạn có chắc chắn muốn đăng xuất khỏi phiên làm việc không?", "Đăng xuất", "Hủy");
        if (!confirm) return;

        if (Navigation.NavigationStack.Count > 1)
        {
            await Navigation.PopToRootAsync();
        }
        else
        {
            // Quay về login
            var authService = IPlatformApplication.Current?.Services.GetService<AuthService>();
            var farmerService = IPlatformApplication.Current?.Services.GetService<FarmerService>();
            if (authService != null && farmerService != null)
            {
                Application.Current!.MainPage = new NavigationPage(new MainPage(authService, farmerService, _telemetryHub));
            }
        }
    }
}
