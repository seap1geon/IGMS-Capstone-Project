using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class WorkspaceTab
{
    public string Icon { get; }
    public string Title { get; }
    public View View { get; }
    public Func<Task>? RefreshAsync { get; }

    public WorkspaceTab(string icon, string title, View view, Func<Task>? refreshAsync = null)
    {
        Icon = icon;
        Title = title;
        View = view;
        RefreshAsync = refreshAsync;
    }
}

public abstract class RoleWorkspacePage : ContentPage
{
    protected readonly AuthService AuthService;
    protected readonly FarmerService FarmerService;

    private readonly Border _topBar;
    private readonly ContentView _bodyContainer;
    private readonly List<WorkspaceTab> _tabs = [];
    private readonly List<Border> _tabBorders = [];
    private readonly List<Label> _tabLabels = [];
    private readonly List<Label> _tabIcons = [];
    private int _currentTabIndex = 0;
    private bool _isLoaded = false;

    protected RoleWorkspacePage(
        AuthService authService,
        FarmerService farmerService,
        string roleBadgeTitle,
        string roleBadgeSubtitle)
    {
        AuthService = authService;
        FarmerService = farmerService;

        BackgroundColor = Color.FromArgb("#F6F9F6");
        NavigationPage.SetHasNavigationBar(this, false);

        _bodyContainer = new ContentView();

        // Top App Bar
        _topBar = new Border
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
                                Text = roleBadgeTitle,
                                FontSize = 16,
                                FontAttributes = FontAttributes.Bold,
                                TextColor = Colors.White
                            },
                            new Label
                            {
                                Text = roleBadgeSubtitle,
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
    }

    protected RoleWorkspacePage(
        AuthService authService,
        FarmerService farmerService,
        string roleSubtitle,
        IReadOnlyList<WorkspaceTab> tabs)
        : this(authService, farmerService, "🌿 IGMS SMART FARM", $"Hệ thống Quản lý Vườn sâm Ngọc Linh · {roleSubtitle}")
    {
        InitializeTabs(tabs);
    }

    protected void InitializeTabs(IEnumerable<WorkspaceTab> tabs)
    {
        _tabs.Clear();
        _tabs.AddRange(tabs);
        _tabBorders.Clear();
        _tabLabels.Clear();
        _tabIcons.Clear();

        var bottomNav = CreateBottomNavBar();

        var mainContainer = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto }, // Top Bar
                new RowDefinition { Height = GridLength.Star }, // Body View
                new RowDefinition { Height = GridLength.Auto }  // Bottom Nav
            },
            Children =
            {
                _topBar,
                _bodyContainer,
                bottomNav
            }
        };
        Grid.SetRow(_topBar, 0);
        Grid.SetRow(_bodyContainer, 1);
        Grid.SetRow(bottomNav, 2);

        Content = mainContainer;

        if (_tabs.Count > 0)
        {
            _bodyContainer.Content = _tabs[0].View;
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!_isLoaded)
        {
            _isLoaded = true;
            await SwitchTabAsync(_currentTabIndex);
        }
    }

    private Border CreateBottomNavBar()
    {
        var grid = new Grid
        {
            ColumnSpacing = 2,
            Padding = new Thickness(6, 6, 6, 10)
        };

        for (int i = 0; i < _tabs.Count; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            var tabItem = CreateTabItem(_tabs[i].Icon, _tabs[i].Title, i);
            grid.Children.Add(tabItem);
        }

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
            HorizontalOptions = LayoutOptions.Center,
            LineBreakMode = LineBreakMode.TailTruncation,
            MaxLines = 1
        };

        _tabIcons.Add(iconLabel);
        _tabLabels.Add(textLabel);

        var border = new Border
        {
            Stroke = Colors.Transparent,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            BackgroundColor = Colors.Transparent,
            Padding = new Thickness(2, 6),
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

    protected override void OnDisappearing()
    {
        if (_currentTabIndex >= 0 && _currentTabIndex < _tabs.Count)
        {
            (_tabs[_currentTabIndex].View as WorkspaceTabView)?.OnTabDeselected();
        }
        base.OnDisappearing();
    }

    public async Task SwitchTabAsync(int index)
    {
        if (index < 0 || index >= _tabs.Count) return;

        if (_currentTabIndex >= 0 && _currentTabIndex < _tabs.Count && _currentTabIndex != index)
        {
            (_tabs[_currentTabIndex].View as WorkspaceTabView)?.OnTabDeselected();
        }

        _currentTabIndex = index;

        for (int i = 0; i < _tabBorders.Count; i++)
        {
            var isSelected = (i == index);
            _tabBorders[i].BackgroundColor = isSelected ? Color.FromArgb("#E8F5E9") : Colors.Transparent;
            _tabLabels[i].TextColor = isSelected ? Color.FromArgb("#1B5E20") : Color.FromArgb("#757575");
        }

        var tab = _tabs[index];
        _bodyContainer.Content = tab.View;

        if (tab.View is WorkspaceTabView tabView)
        {
            try
            {
                await tabView.OnTabSelectedAsync();
            }
            catch
            {
            }
        }

        if (tab.RefreshAsync != null)
        {
            try
            {
                await tab.RefreshAsync();
            }
            catch
            {
                // Let individual page handlers manage exceptions
            }
        }
    }

    public static View ExtractContent(object pageOrView)
    {
        if (pageOrView is ContentPage contentPage)
        {
            var content = contentPage.Content;
            contentPage.Content = null;
            return content ?? new VerticalStackLayout();
        }
        if (pageOrView is View view)
        {
            return view;
        }
        return new VerticalStackLayout();
    }

    private async Task LogoutAsync()
    {
        var confirm = await DisplayAlert("Đăng xuất", "Bạn có chắc chắn muốn đăng xuất khỏi phiên làm việc không?", "Đăng xuất", "Hủy");
        if (!confirm) return;

        try
        {
            await AuthService.LogoutAsync();
        }
        catch
        {
            // Ignore logout errors
        }

        if (Application.Current != null)
        {
            Application.Current.MainPage = new NavigationPage(new MainPage(AuthService, FarmerService))
            {
                BarBackgroundColor = Color.FromArgb("#1B5E20"),
                BarTextColor = Colors.White
            };
        }
    }
}
