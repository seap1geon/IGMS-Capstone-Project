using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public sealed class AdminAccountPage : ContentPage
{
    private readonly ManagementService _management;
    private readonly Label _profile = new() { FontSize = 16, LineHeight = 1.6 };
    private readonly Entry _name = new() { Placeholder = "Họ và tên" };
    private readonly Entry _email = new() { Placeholder = "Email", Keyboard = Keyboard.Email };
    private readonly Picker _role = new() { Title = "Vai trò" };
    private readonly Picker _garden = new() { Title = "Gán vườn (không bắt buộc)" };
    private List<GardenSummary> _gardens = [];

    public AdminAccountPage(ManagementService management)
    {
        _management = management;
        _role.ItemsSource = new List<string> { "Farmer", "FarmManager", "SystemAdmin" };
        var heading = new Label { Text = "Tài khoản quản trị", FontSize = 28, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#2E7D32") };
        var inviteHeading = new Label { Text = "Mời người dùng mới", FontSize = 20, FontAttributes = FontAttributes.Bold, Margin = new Thickness(0, 12, 0, 0) };
        var invite = new Button { Text = "Gửi lời mời" }; invite.Clicked += async (_, _) => await InviteAsync();
        Content = new ScrollView { Content = new VerticalStackLayout { Padding = 20, Spacing = 12, Children = { heading, _profile, inviteHeading, _name, _email, _role, _garden, invite } } };
    }
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            var current = await _management.GetCurrentUserAsync();
            _profile.Text = $"{current.FullName}\n{current.Email}\nVai trò: {string.Join(", ", current.Roles)}";
            _gardens = await _management.GetGardensAsync(); _garden.ItemsSource = _gardens; _garden.ItemDisplayBinding = new Binding("Name");
        }
        catch (Exception ex) { _profile.Text = ex.Message; }
    }
    private async Task InviteAsync()
    {
        if (string.IsNullOrWhiteSpace(_name.Text) || string.IsNullOrWhiteSpace(_email.Text) || _role.SelectedItem is not string role) { await DisplayAlert("Mời người dùng", "Nhập họ tên, email và chọn vai trò.", "Đóng"); return; }
        try
        {
            await _management.InviteUserAsync(new RegisterUserRequest(_email.Text.Trim(), _name.Text.Trim(), role, (_garden.SelectedItem as GardenSummary)?.Id));
            await DisplayAlert("Mời người dùng", "Đã tạo lời mời tài khoản.", "Đóng"); _name.Text = _email.Text = string.Empty; _role.SelectedItem = null; _garden.SelectedItem = null;
        }
        catch (Exception ex) { await DisplayAlert("Không thể tạo lời mời", ex.Message, "Đóng"); }
    }
}
