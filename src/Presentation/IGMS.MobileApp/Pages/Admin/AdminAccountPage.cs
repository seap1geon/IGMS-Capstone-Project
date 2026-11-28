using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class AdminAccountPage : WorkspaceTabView
{
    private readonly ManagementService _management;
    private readonly Label _profile = new() { FontSize = 14, LineHeight = 1.5, TextColor = Color.FromArgb("#24352A") };
    private readonly Entry _name = new() { Placeholder = "Họ và tên", BackgroundColor = Color.FromArgb("#F6F9F6") };
    private readonly Entry _email = new() { Placeholder = "Email", Keyboard = Keyboard.Email, BackgroundColor = Color.FromArgb("#F6F9F6") };
    private readonly Picker _role = new() { Title = "Chọn vai trò", BackgroundColor = Color.FromArgb("#F6F9F6") };
    private readonly Picker _garden = new() { Title = "Gán vườn (không bắt buộc)", BackgroundColor = Color.FromArgb("#F6F9F6") };
    private readonly Label _status = new() { FontSize = 13, TextColor = Color.FromArgb("#66756B"), IsVisible = false };
    private readonly RefreshView _refreshView;
    private readonly Grid _invitePopup;
    private readonly Grid _loadingOverlay;
    private readonly Button _sendInvite = new() { Text = "Gửi lời mời", BackgroundColor = Color.FromArgb("#2E7D32"), TextColor = Colors.White, CornerRadius = 10, FontAttributes = FontAttributes.Bold };
    private readonly Button _cancelInvite = new() { Text = "Hủy", BackgroundColor = Color.FromArgb("#EEF3EF"), TextColor = Color.FromArgb("#315747"), CornerRadius = 10 };
    private readonly ActivityIndicator _loadingIndicator = new() { Color = Color.FromArgb("#2E7D32"), IsRunning = false, VerticalOptions = LayoutOptions.Center };
    private List<GardenSummary> _gardens = [];

    public AdminAccountPage(ManagementService management)
    {
        _management = management;
        BackgroundColor = Color.FromArgb("#F6F9F6");
        _role.ItemsSource = new List<string> { "Farmer", "FarmManager" };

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
        openInvite.Clicked += (_, _) => OpenInvitePopup();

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

        _invitePopup = CreateInvitePopup();
        _loadingOverlay = CreateLoadingOverlay();
        Content = new Grid
        {
            Children = { _refreshView, _invitePopup, _loadingOverlay }
        };
    }

    public override Task OnTabSelectedAsync() => LoadProfileAsync();

    public async Task LoadProfileAsync()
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
        if (_loadingOverlay.IsVisible)
            return;

        if (string.IsNullOrWhiteSpace(_name.Text) || string.IsNullOrWhiteSpace(_email.Text) || _role.SelectedItem is not string role)
        {
            _status.Text = "Nhập họ tên, email và chọn vai trò để tiếp tục.";
            _status.TextColor = Color.FromArgb("#A04B00");
            _status.IsVisible = true;
            return;
        }

        var succeeded = false;
        SetSubmitting(true);
        try
        {
            await _management.InviteUserAsync(new RegisterUserRequest(_email.Text.Trim(), _name.Text.Trim(), role, (_garden.SelectedItem as GardenSummary)?.Id));
            ResetInviteForm();
            _invitePopup.IsVisible = false;
            succeeded = true;
        }
        catch (Exception)
        {
            _status.Text = "Không thể tạo lời mời. Kiểm tra thông tin và thử lại.";
            _status.TextColor = Color.FromArgb("#B3261E");
            _status.IsVisible = true;
        }
        finally
        {
            SetSubmitting(false);
        }

        if (succeeded)
            await WorkspaceDialogs.DisplayAlertAsync("Đã gửi lời mời", "Lời mời tài khoản đã được tạo.", "Đóng");
    }

    private Grid CreateInvitePopup()
    {
        var closeButton = new Button
        {
            Text = "×",
            FontSize = 24,
            Padding = new Thickness(10, 0),
            BackgroundColor = Colors.Transparent,
            TextColor = Color.FromArgb("#66756B"),
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Center
        };
        closeButton.Clicked += (_, _) => CloseInvitePopup();
        _cancelInvite.Clicked += (_, _) => CloseInvitePopup();
        _sendInvite.Clicked += async (_, _) => await InviteAsync();

        var title = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            Children =
            {
                new VerticalStackLayout
                {
                    Spacing = 3,
                    Children =
                    {
                        new Label { Text = "MỜI NGƯỜI DÙNG", FontSize = 11, FontAttributes = FontAttributes.Bold, CharacterSpacing = .7, TextColor = Color.FromArgb("#2E7D32") },
                        new Label { Text = "Thông tin tài khoản", FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20") }
                    }
                },
                closeButton
            }
        };
        Grid.SetColumn(closeButton, 1);

        var formCard = new Border
        {
            Stroke = Color.FromArgb("#E0ECE0"),
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            BackgroundColor = Colors.White,
            Padding = 20,
            MaximumWidthRequest = 460,
            Content = new VerticalStackLayout
            {
                Spacing = 14,
                Children =
                {
                    title,
                    new Label { Text = "Nhập tên, email và quyền truy cập của thành viên mới.", FontSize = 13, TextColor = Color.FromArgb("#66756B") },
                    _name,
                    _email,
                    _role,
                    _garden,
                    _status,
                    new Grid
                    {
                        ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
                        ColumnSpacing = 10,
                        Children = { _cancelInvite, _sendInvite }
                    }
                }
            }
        };
        Grid.SetColumn(_sendInvite, 1);

        return new Grid
        {
            IsVisible = false,
            ZIndex = 10,
            BackgroundColor = Color.FromArgb("#99000000"),
            Children =
            {
                new ScrollView
                {
                    VerticalOptions = LayoutOptions.Center,
                    HorizontalOptions = LayoutOptions.Fill,
                    Margin = new Thickness(16, 24),
                    Content = formCard
                }
            }
        };
    }

    private Grid CreateLoadingOverlay() => new()
    {
        IsVisible = false,
        ZIndex = 20,
        BackgroundColor = Color.FromArgb("#99000000"),
        Children =
        {
            new Border
            {
                Stroke = Color.FromArgb("#E0ECE0"),
                StrokeShape = new RoundRectangle { CornerRadius = 16 },
                BackgroundColor = Colors.White,
                Padding = 24,
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center,
                Content = new VerticalStackLayout
                {
                    Spacing = 14,
                    HorizontalOptions = LayoutOptions.Center,
                    Children =
                    {
                        _loadingIndicator,
                        new Label { Text = "Đang tạo lời mời tài khoản...", FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20"), HorizontalTextAlignment = TextAlignment.Center }
                    }
                }
            }
        }
    };

    private void OpenInvitePopup()
    {
        _status.Text = string.Empty;
        _status.IsVisible = false;
        _invitePopup.IsVisible = true;
    }

    private void CloseInvitePopup()
    {
        if (_loadingOverlay.IsVisible)
            return;

        ResetInviteForm();
        _invitePopup.IsVisible = false;
    }

    private void ResetInviteForm()
    {
        _name.Text = string.Empty;
        _email.Text = string.Empty;
        _role.SelectedItem = null;
        _garden.SelectedItem = null;
        _status.Text = string.Empty;
        _status.IsVisible = false;
    }

    private void SetSubmitting(bool isSubmitting)
    {
        _loadingOverlay.IsVisible = isSubmitting;
        _loadingIndicator.IsRunning = isSubmitting;
        _sendInvite.IsEnabled = !isSubmitting;
        _cancelInvite.IsEnabled = !isSubmitting;
    }
}
