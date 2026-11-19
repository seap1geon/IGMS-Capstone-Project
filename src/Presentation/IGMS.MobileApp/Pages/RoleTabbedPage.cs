using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public abstract class RoleTabbedPage : TabbedPage
{
    private readonly AuthService _authService;
    private readonly FarmerService _farmerService;
    private readonly TelemetryHubService _telemetryHub;

    protected RoleTabbedPage(AuthService authService, FarmerService farmerService, TelemetryHubService telemetryHub, string roleSubtitle)
    {
        _authService = authService;
        _farmerService = farmerService;
        _telemetryHub = telemetryHub;

        Title = "IGMS SMART FARM";
        BarBackgroundColor = Color.FromArgb("#1B5E20");
        BarTextColor = Colors.White;
        SelectedTabColor = Color.FromArgb("#C8E6C9");
        UnselectedTabColor = Color.FromArgb("#81C784");
        BackgroundColor = Color.FromArgb("#F6F9F6");

        NavigationPage.SetHasBackButton(this, false);
        NavigationPage.SetTitleView(this, CreateTopBar(roleSubtitle));
    }

    protected static FontImageSource CreateTabIcon(string glyph) => new()
    {
        Glyph = glyph,
        Size = 18
    };

    private View CreateTopBar(string roleSubtitle)
    {
        var title = new VerticalStackLayout
        {
            Spacing = 1,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label
                {
                    Text = "🌿 IGMS SMART FARM",
                    FontSize = 15,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = Colors.White,
                    LineBreakMode = LineBreakMode.TailTruncation
                },
                new Label
                {
                    Text = roleSubtitle,
                    FontSize = 10,
                    TextColor = Color.FromArgb("#C8E6C9"),
                    LineBreakMode = LineBreakMode.TailTruncation
                }
            }
        };

        var logout = new Border
        {
            Stroke = Color.FromArgb("#81C784"),
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            BackgroundColor = Color.FromArgb("#2E7D32"),
            Padding = new Thickness(9, 6),
            VerticalOptions = LayoutOptions.Center,
            Content = new Label
            {
                Text = "🚪 Đăng xuất",
                FontSize = 10,
                FontAttributes = FontAttributes.Bold,
                TextColor = Colors.White
            }
        };
        logout.GestureRecognizers.Add(new TapGestureRecognizer
        {
            Command = new Command(async () => await LogoutAsync())
        });

        return new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto }
            },
            Padding = new Thickness(0, 0, 8, 0),
            Children = { title, logout }
        };
    }

    private async Task LogoutAsync()
    {
        if (!await DisplayAlert("Đăng xuất", "Bạn có muốn kết thúc phiên làm việc này không?", "Đăng xuất", "Ở lại"))
        {
            return;
        }

        await _authService.LogoutAsync();
        Application.Current!.MainPage = CreateLoginNavigation();
    }

    private NavigationPage CreateLoginNavigation() => new(new MainPage(_authService, _farmerService, _telemetryHub))
    {
        BarBackgroundColor = Color.FromArgb("#1B5E20"),
        BarTextColor = Colors.White
    };
}
