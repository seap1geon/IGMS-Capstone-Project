using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class AdminAccountPage : ContentPage
{
    private readonly ManagementService _management;
    private readonly Label _profile = new() { FontSize = 14, LineHeight = 1.5, TextColor = Color.FromArgb("#24352A") };
    private readonly Entry _name = new() { Placeholder = "Họ và tên", BackgroundColor = Color.FromArgb("#F6F9F6") };
    private readonly Entry _email = new() { Placeholder = "Email", Keyboard = Keyboard.Email, BackgroundColor = Color.FromArgb("#F6F9F6") };
    private readonly Picker _role = new() { Title = "Chọn vai trò", BackgroundColor = Color.FromArgb("#F6F9F6") };
    private readonly Picker _garden = new() { Title = "Gán vườn (không bắt buộc)", BackgroundColor = Color.FromArgb("#F6F9F6") };
    private readonly Label _status = new() { FontSize = 13, TextColor = Color.FromArgb("#66756B") };
    private readonly RefreshView _refreshView;
    private List<GardenSummary> _gardens = [];

    public AdminAccountPage(ManagementService management)
    {
        _management = management;
        Title = "Tài khoản";
        BackgroundColor = Color.FromArgb("#F6F9F6");
        _role.ItemsSource = new List<string> { "Farmer", "FarmManager", "SystemAdmin" };

        var header = new VerticalStackLayout
        {
            Spacing = 3,
            Children =
            {
                new Label { Text = "QUẢN TRỊ HỆ THỐNG", FontSize = 11, FontAttributes = FontAttributes.Bold, CharacterSpacing = 1, TextColor = Color.FromArgb("#2E7D32") },
                new Label { Text = "Tài khoản & quyền truy cập", FontSize = 24, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20") },
                new Label { Text = "Quản lý hồ sơ của bạn và mời thành viên mới.", FontSize = 13, TextColor = Color.FromArgb("#66756B") }
            }
        };

        var profileCard = new Border
        {
            Stroke = Color.FromArgb("#E0ECE0"),
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            BackgroundColor = Colors.White,
            Padding = 16,
            Content = new VerticalStackLayout
            {
                Spacing = 8,
                Children =
                {
                    new Label { Text = "HỒ SƠ QUẢN TRỊ", FontSize = 11, FontAttributes = FontAttributes.Bold, CharacterSpacing = .7, TextColor = Color.FromArgb("#66756B") },
                    _profile
                }
            }
        };

        var sendInvite = new Button
        {
            Text = "Gửi lời mời",
            BackgroundColor = Color.FromArgb("#2E7D32"),
            TextColor = Colors.White,
            CornerRadius = 10,
            FontAttributes = FontAttributes.Bold
        };
        sendInvite.Clicked += async (_, _) => await InviteAsync();

        var inviteCard = new Border
        {
            Stroke = Color.FromArgb("#E0ECE0"),
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            BackgroundColor = Colors.White,
            Padding = 16,
            Content = new VerticalStackLayout
            {
                Spacing = 12,
                Children =
                {
                    new VerticalStackLayout
                    {
                        Spacing = 3,
                        Children =
                        {
                            new Label { Text = "MỜI NGƯỜI DÙNG", FontSize = 11, FontAttributes = FontAttributes.Bold, CharacterSpacing = .7, TextColor = Color.FromArgb("#2E7D32") },
                            new Label { Text = "Tạo lời mời tài khoản", FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20") },
                            new Label { Text = "Chọn vai trò và tùy chọn gán vườn.", FontSize = 13, TextColor = Color.FromArgb("#66756B") }
                        }
                    },
                    _name,
                    _email,
                    _role,
                    _garden,
                    _status,
                    sendInvite
                }
            }
        };

        _refreshView = new RefreshView
        {
            RefreshColor = Color.FromArgb("#2E7D32"),
            Content = new ScrollView
            {
                Content = new VerticalStackLayout
                {
                    Padding = new Thickness(20, 18, 20, 28),
                    Spacing = 16,
                    Children = { header, profileCard, inviteCard }
                }
            }
        };
        _refreshView.Refreshing += async (_, _) => await LoadProfileAsync();
        Content = _refreshView;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadProfileAsync();
    }

    private async Task LoadProfileAsync()
    {
        _refreshView.IsRefreshing = true;
        try
        {
            var current = await _management.GetCurrentUserAsync();
            _profile.Text = $"{current.FullName}\n{current.Email}\nVai trò: {string.Join(", ", current.Roles)}";
            _gardens = await _management.GetGardensAsync();
            _garden.ItemsSource = _gardens;
            _garden.ItemDisplayBinding = new Binding("Name");
        }
        catch (Exception)
        {
            _profile.Text = "Không thể tải hồ sơ. Kiểm tra kết nối rồi thử lại.";
        }
        finally
        {
            _refreshView.IsRefreshing = false;
        }
    }

    private async Task InviteAsync()
    {
        if (string.IsNullOrWhiteSpace(_name.Text) || string.IsNullOrWhiteSpace(_email.Text) || _role.SelectedItem is not string role)
        {
            _status.Text = "Nhập họ tên, email và chọn vai trò để tiếp tục.";
            _status.TextColor = Color.FromArgb("#A04B00");
            return;
        }

        try
        {
            await _management.InviteUserAsync(new RegisterUserRequest(_email.Text.Trim(), _name.Text.Trim(), role, (_garden.SelectedItem as GardenSummary)?.Id));
            _status.Text = "Đã tạo lời mời tài khoản.";
            _status.TextColor = Color.FromArgb("#1B5E20");
            _name.Text = _email.Text = string.Empty;
            _role.SelectedItem = null;
            _garden.SelectedItem = null;
        }
        catch (Exception)
        {
            _status.Text = "Không thể tạo lời mời. Kiểm tra thông tin và thử lại.";
            _status.TextColor = Color.FromArgb("#B3261E");
        }
    }
}
