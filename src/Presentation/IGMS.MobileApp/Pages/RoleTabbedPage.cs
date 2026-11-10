using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public abstract class RoleTabbedPage : TabbedPage
{
    private readonly AuthService _authService;
    private readonly FarmerService _farmerService;

    protected RoleTabbedPage(AuthService authService, FarmerService farmerService)
    {
        _authService = authService;
        _farmerService = farmerService;

        Title = "IGMS SMART FARM";
        BarBackgroundColor = Color.FromArgb("#1B5E20");
        BarTextColor = Colors.White;
        SelectedTabColor = Color.FromArgb("#C8E6C9");
        UnselectedTabColor = Color.FromArgb("#A5C6A7");
        BackgroundColor = Color.FromArgb("#F6F9F6");

        ToolbarItems.Add(new ToolbarItem
        {
            Text = "Đăng xuất",
            Order = ToolbarItemOrder.Primary,
            Priority = 0,
            Command = new Command(async () => await LogoutAsync())
        });
    }

    private async Task LogoutAsync()
    {
        if (!await DisplayAlertAsync("Đăng xuất", "Bạn có muốn kết thúc phiên làm việc này không?", "Đăng xuất", "Ở lại"))
        {
            return;
        }

        await _authService.LogoutAsync();
        Application.Current!.MainPage = CreateLoginNavigation();
    }

    private NavigationPage CreateLoginNavigation() => new(new MainPage(_authService, _farmerService))
    {
        BarBackgroundColor = Color.FromArgb("#1B5E20"),
        BarTextColor = Colors.White
    };
}
