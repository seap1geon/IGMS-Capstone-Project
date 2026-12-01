using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class AdminAccountPage : WorkspaceTabView
{
    private readonly ManagementService _management;
    private readonly Label _profile = new() { FontSize = 14, LineHeight = 1.5, TextColor = Color.FromArgb("#24352A") };
    private readonly RefreshView _refreshView;
    private List<GardenSummary> _gardens = [];

    public AdminAccountPage(ManagementService management)
    {
        _management = management;
        BackgroundColor = Color.FromArgb("#F6F9F6");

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

        var openInvite = new Button
        {
            Text = "Tạo lời mời tài khoản",
            BackgroundColor = Color.FromArgb("#2E7D32"),
            TextColor = Colors.White,
            CornerRadius = 10,
            FontAttributes = FontAttributes.Bold
        };
        openInvite.Clicked += async (_, _) => await WorkspaceDialogs.PushPageAsync(new AdminInvitePage(_management, _gardens));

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
                            new Label { Text = "Mời thành viên mới", FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20") },
                            new Label { Text = "Nhập thông tin tài khoản và chọn quyền truy cập trong biểu mẫu mời.", FontSize = 13, TextColor = Color.FromArgb("#66756B") }
                        }
                    },
                    openInvite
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

    public override Task OnTabSelectedAsync() => LoadProfileAsync();

    private async Task LoadProfileAsync()
    {
        _refreshView.IsRefreshing = true;
        try
        {
            var current = await _management.GetCurrentUserAsync();
            _profile.Text = $"{current.FullName}\n{current.Email}\nVai trò: {string.Join(", ", current.Roles)}";
            _gardens = await _management.GetGardensAsync();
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
}
