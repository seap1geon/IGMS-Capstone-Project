using IGMS.MobileApp.Services;
using IGMS.MobileApp.Models;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed record WorkspaceTab(string Icon, string Title, WorkspaceTabView View);

public abstract class RoleWorkspacePage : ContentPage
{
    private readonly AuthService _authService;
    private readonly FarmerService _farmerService;
    private readonly TelemetryHubService _telemetryHub;
    private readonly ContentView _body = new();
    private readonly bool _showFarmerAssignmentState;
    private readonly List<Border> _tabBorders = [];
    private readonly List<Label> _tabLabels = [];
    private WorkspaceTab? _selectedTab;
    private FarmerContext? _assignmentContext;
    private bool _isVisible;

    protected RoleWorkspacePage(AuthService authService, FarmerService farmerService, TelemetryHubService telemetryHub, string roleSubtitle, IReadOnlyList<WorkspaceTab> tabs, bool showNotificationSettings, bool showFarmerAssignmentState = false)
    {
        _authService = authService;
        _farmerService = farmerService;
        _telemetryHub = telemetryHub;
        _showFarmerAssignmentState = showFarmerAssignmentState;
        Title = "IGMS SMART FARM";
        BackgroundColor = Color.FromArgb("#F6F9F6");
        NavigationPage.SetHasNavigationBar(this, false);

        var roleHeading = new VerticalStackLayout
        {
            Spacing = 1,
            Children =
            {
                new Label { Text = "🌿 IGMS SMART FARM", FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation },
                new Label { Text = "Hệ thống Quản lý Vườn sâm Ngọc Linh", FontSize = 11, TextColor = Color.FromArgb("#C8E6C9"), MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation },
                new Label { Text = roleSubtitle, FontSize = 11, TextColor = Color.FromArgb("#C8E6C9"), MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation }
            }
        };
        var settingsButton = CreateSettingsButton(showNotificationSettings);
        Grid.SetColumn(settingsButton, 1);

        var topBar = new Border
        {
            Stroke = Colors.Transparent,
            BackgroundColor = Color.FromArgb("#1B5E20"),
            Padding = new Thickness(16, 12),
            Content = new Grid
            {
                ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                ColumnSpacing = 12,
                Children =
                {
                    roleHeading,
                    settingsButton
                }
            }
        };
        var bottomGrid = new Grid { ColumnSpacing = 4, Padding = new Thickness(8, 8, 8, 12) };
        for (var i = 0; i < tabs.Count; i++)
        {
            bottomGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            bottomGrid.Children.Add(CreateTabItem(tabs[i], i));
        }

        var bottomBar = new Border
        {
            Stroke = Color.FromArgb("#E0ECE0"),
            StrokeThickness = 1,
            BackgroundColor = Colors.White,
            Content = bottomGrid
        };

        var layout = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) },
            Children = { topBar, _body, bottomBar }
        };
        Grid.SetRow(topBar, 0);
        Grid.SetRow(_body, 1);
        Grid.SetRow(bottomBar, 2);
        Content = layout;

        if (tabs.Count > 0)
        {
            _selectedTab = tabs[0];
            _body.Content = tabs[0].View;
            _tabBorders[0].BackgroundColor = Color.FromArgb("#E8F5E9");
            _tabLabels[0].TextColor = Color.FromArgb("#1B5E20");
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _isVisible = true;
        if (_showFarmerAssignmentState && await ShowAssignmentStateIfNeededAsync()) return;
        if (_selectedTab is not null)
            await WorkspaceDialogs.RunWithLoadingAsync("Đang tải dữ liệu…", _selectedTab.View.OnTabSelectedAsync);
    }

    protected override void OnDisappearing()
    {
        _isVisible = false;
        _selectedTab?.View.OnTabDeselected();
        base.OnDisappearing();
    }

    private Border CreateSettingsButton(bool showNotificationSettings)
    {
        var button = new Border
        {
            Stroke = Color.FromArgb("#81C784"),
            BackgroundColor = Color.FromArgb("#2E7D32"),
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            Padding = new Thickness(10, 6),
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Center,
            Content = new Label { Text = "⚙ Settings", FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = Colors.White }
        };
        button.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(async () => await SettingsNavigation.OpenAsync(this, showNotificationSettings)) });
        return button;
    }

    private Border CreateTabItem(WorkspaceTab tab, int index)
    {
        var label = new Label
        {
            Text = tab.Title,
            FontSize = 10,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#757575"),
            HorizontalOptions = LayoutOptions.Center,
            LineBreakMode = LineBreakMode.TailTruncation
        };
        var border = new Border
        {
            Stroke = Colors.Transparent,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            BackgroundColor = Colors.Transparent,
            Padding = new Thickness(4, 6),
            Content = new VerticalStackLayout
            {
                Spacing = 2,
                Children = { new Label { Text = tab.Icon, FontSize = 18, HorizontalOptions = LayoutOptions.Center }, label }
            }
        };
        border.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(async () => await SelectTabAsync(tab, index)) });
        _tabBorders.Add(border);
        _tabLabels.Add(label);
        Grid.SetColumn(border, index);
        return border;
    }

    private async Task SelectTabAsync(WorkspaceTab tab, int index)
    {
        if (_showFarmerAssignmentState && await ShowAssignmentStateIfNeededAsync())
        {
            _selectedTab = tab;
            _body.Content = CreateAssignmentStateView();
            UpdateTabSelection(index);
            return;
        }

        if (ReferenceEquals(_selectedTab, tab))
        {
            if (_isVisible)
                await WorkspaceDialogs.RunWithLoadingAsync("Đang tải dữ liệu…", tab.View.OnTabSelectedAsync);
            return;
        }

        _selectedTab?.View.OnTabDeselected();
        _selectedTab = tab;
        MobileThemeStyler.Apply(tab.View);
        _body.Content = tab.View;
        UpdateTabSelection(index);
        if (_isVisible)
            await WorkspaceDialogs.RunWithLoadingAsync("Đang tải dữ liệu…", tab.View.OnTabSelectedAsync);
    }

    private void UpdateTabSelection(int index)
    {
        for (var i = 0; i < _tabBorders.Count; i++)
        {
            var selected = i == index;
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

    private async Task<bool> ShowAssignmentStateIfNeededAsync()
    {
        FarmerContext context;
        try
        {
            context = await _farmerService.GetContextAsync();
        }
        catch
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(context.GardenName) && context.HasAssignedParcels)
        {
            _assignmentContext = null;
            if (_body.Content is AssignmentStateView)
            {
                _body.Content = _selectedTab?.View;
            }
            return false;
        }

        _assignmentContext = context;
        _selectedTab?.View.OnTabDeselected();
        _body.Content = CreateAssignmentStateView();
        return true;
    }

    private AssignmentStateView CreateAssignmentStateView() => new(
        _assignmentContext is null || string.IsNullOrWhiteSpace(_assignmentContext.GardenName),
        _assignmentContext?.GardenName);

    private async Task LogoutAsync()
    {
        if (!await DisplayAlert("Đăng xuất", "Bạn có muốn kết thúc phiên làm việc này không?", "Đăng xuất", "Ở lại"))
            return;
        await _authService.LogoutAsync();
        await MobileNavigation.ShowLoginAsync(_authService, _farmerService, _telemetryHub);
    }
}

internal sealed class AssignmentStateView : ContentView
{
    public AssignmentStateView(bool noGarden, string? gardenName)
    {
        var title = noGarden ? "Chưa được phân công vào vườn" : "Chưa được phân công lô canh tác";
        var message = noGarden
            ? "Tài khoản của bạn hiện chưa được gán vào vườn nào. Vui lòng liên hệ Quản lý vườn để được phân công."
            : $"Bạn đã được gán vào {gardenName}, nhưng chưa được giao lô canh tác. Vui lòng liên hệ Quản lý vườn để được phân công lô.";
        Content = new Grid
        {
            Padding = new Thickness(24),
            Children =
            {
                new Border
                {
                    Stroke = Color.FromArgb("#B6E2CE"),
                    StrokeThickness = 1,
                    StrokeShape = new RoundRectangle { CornerRadius = 20 },
                    BackgroundColor = Colors.White,
                    Padding = new Thickness(22),
                    VerticalOptions = LayoutOptions.Center,
                    Content = new VerticalStackLayout
                    {
                        Spacing = 12,
                        HorizontalOptions = LayoutOptions.Fill,
                        Children =
                        {
                            new Label { Text = "🌱", FontSize = 38, HorizontalTextAlignment = TextAlignment.Center },
                            new Label { Text = title, FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = FarmerUi.GreenDark, HorizontalTextAlignment = TextAlignment.Center },
                            new Label { Text = message, FontSize = 14, TextColor = FarmerUi.Muted, HorizontalTextAlignment = TextAlignment.Center, LineBreakMode = LineBreakMode.WordWrap }
                        }
                    }
                }
            }
        };
    }
}
