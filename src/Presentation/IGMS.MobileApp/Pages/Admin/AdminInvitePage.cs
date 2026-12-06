using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class AdminInvitePage : ContentPage
{
    private readonly ManagementService _management;
    private readonly Entry _name = new() { Placeholder = "Họ và tên", BackgroundColor = Color.FromArgb("#F6F9F6") };
    private readonly Entry _email = new() { Placeholder = "Email", Keyboard = Keyboard.Email, BackgroundColor = Color.FromArgb("#F6F9F6") };
    private readonly OptionSelector _role = new() { Title = "Chọn vai trò", BackgroundColor = Color.FromArgb("#F6F9F6") };
    private readonly OptionSelector _garden = new() { Title = "Gán vườn (không bắt buộc)", BackgroundColor = Color.FromArgb("#F6F9F6") };
    private readonly Label _status = new() { FontSize = 13, TextColor = Color.FromArgb("#66756B"), IsVisible = false };
    private readonly ActivityIndicator _loading = new() { Color = Color.FromArgb("#2E7D32"), IsRunning = false, IsVisible = false };
    private readonly Button _submit = new() { Text = "Gửi lời mời", BackgroundColor = Color.FromArgb("#2E7D32"), TextColor = Colors.White, CornerRadius = 10, FontAttributes = FontAttributes.Bold };
    private readonly Button _resend = new() { Text = "Gửi lại lời mời", BackgroundColor = Color.FromArgb("#E8F5E9"), TextColor = Color.FromArgb("#1B5E20"), CornerRadius = 10, FontAttributes = FontAttributes.Bold, IsVisible = false };
    private string? _pendingUserId;
    private bool _isSubmitting;
    private bool _succeeded;

    public AdminInvitePage(ManagementService management, IReadOnlyList<GardenSummary> gardens)
    {
        _management = management;
        Title = "Mời người dùng";
        BackgroundColor = Color.FromArgb("#F6F9F6");
        NavigationPage.SetHasNavigationBar(this, false);
        _role.ItemsSource = new List<string> { "SystemAdmin", "FarmManager", "Farmer" };
        _role.Borderless = true;
        _garden.ItemsSource = gardens.ToList();
        _garden.Borderless = true;
        _garden.ItemDisplayBinding = new Binding("Name");
        var gardenField = Field("VƯỜN CỦA NÔNG HỘ · CHỈ DÀNH CHO FARMER", _garden);
        gardenField.IsVisible = false;
        _role.SelectedIndexChanged += (_, _) =>
        {
            var isFarmer = string.Equals(_role.SelectedItem as string, "Farmer", StringComparison.Ordinal);
            gardenField.IsVisible = isFarmer;
            if (!isFarmer) _garden.SelectedItem = null;
        };

        var back = new Border
        {
            Stroke = Color.FromArgb("#81C784"),
            BackgroundColor = Color.FromArgb("#2E7D32"),
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            Padding = new Thickness(12, 8),
            Content = new Label { Text = "←  Quay lại", FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = Colors.White }
        };
        back.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(async () => await GoBackAsync()) });
        var topBar = new Border
        {
            Stroke = Colors.Transparent,
            BackgroundColor = Color.FromArgb("#1B5E20"),
            Padding = new Thickness(14, 10),
            Content = new HorizontalStackLayout
            {
                Spacing = 12,
                Children =
                {
                    back,
                    new VerticalStackLayout
                    {
                        Spacing = 2,
                        VerticalOptions = LayoutOptions.Center,
                        Children =
                        {
                            new Label { Text = "Mời thành viên mới", FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                            new Label { Text = "Tạo lời mời và phân quyền truy cập", FontSize = 11, TextColor = Color.FromArgb("#C8E6C9") }
                        }
                    }
                }
            }
        };

        _submit.Clicked += OnSubmitClicked;
        _resend.Clicked += OnResendClicked;
        var form = new Border
        {
            Stroke = Color.FromArgb("#E0ECE0"),
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            BackgroundColor = Colors.White,
            Padding = 18,
            Content = new VerticalStackLayout
            {
                Spacing = 13,
                Children =
                {
                    new VerticalStackLayout
                    {
                        Spacing = 3,
                        Children =
                        {
                            new Label { Text = "THÔNG TIN TÀI KHOẢN", FontSize = 11, FontAttributes = FontAttributes.Bold, CharacterSpacing = .7, TextColor = Color.FromArgb("#2E7D32") },
                            new Label { Text = "Nhập thông tin thành viên", FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1B5E20") },
                            new Label { Text = "Tài khoản sẽ nhận email để xác nhận địa chỉ và tự đặt mật khẩu.", FontSize = 13, TextColor = Color.FromArgb("#66756B") }
                        }
                    },
                    Field("HỌ VÀ TÊN", _name),
                    Field("EMAIL", _email),
                    Field("VAI TRÒ", _role),
                    gardenField,
                    _status,
                    _loading,
                    _resend,
                    _submit
                }
            }
        };
        Content = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) },
            Children = { topBar, new ScrollView { Content = new VerticalStackLayout { Padding = new Thickness(20, 18, 20, 28), Children = { form } } } }
        };
        ((Grid)Content).SetRow(((Grid)Content).Children[1], 1);
    }

    private static Border Field(string title, View input) => new()
    {
        Stroke = Color.FromArgb("#E0ECE0"),
        StrokeShape = new RoundRectangle { CornerRadius = 10 },
        BackgroundColor = Colors.White,
        Padding = new Thickness(11, 7),
        Content = new VerticalStackLayout
        {
            Spacing = 2,
            Children = { new Label { Text = title, FontSize = 9, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#66756B") }, input }
        }
    };

    private async void OnSubmitClicked(object? sender, EventArgs e)
    {
        if (_succeeded)
        {
            await GoBackAsync();
            return;
        }
        if (_isSubmitting) return;
        if (string.IsNullOrWhiteSpace(_name.Text) || string.IsNullOrWhiteSpace(_email.Text) || _role.SelectedItem is not string role)
        {
            SetStatus("Nhập họ tên, email và chọn vai trò để tiếp tục.", Color.FromArgb("#A04B00"));
            return;
        }

        _isSubmitting = true;
        _submit.IsEnabled = false;
        _loading.IsVisible = _loading.IsRunning = true;
        _status.IsVisible = false;
        try
        {
            var result = await WorkspaceDialogs.RunWithLoadingAsync("Đang gửi lời mời…", () =>
                _management.InviteUserAsync(new RegisterUserRequest(
                    _email.Text.Trim(), _name.Text.Trim(), role,
                    role == "Farmer" ? (_garden.SelectedItem as GardenSummary)?.Id : null)));
            _pendingUserId = result.UserId;
            _succeeded = true;
            _submit.Text = "Hoàn tất";
            _resend.IsVisible = !string.IsNullOrWhiteSpace(_pendingUserId);
            SetStatus(result.Message, result.EmailSent ? Color.FromArgb("#1B5E20") : Color.FromArgb("#A04B00"));
        }
        catch (Exception)
        {
            SetStatus("Không thể tạo lời mời. Kiểm tra thông tin và thử lại.", Color.FromArgb("#B3261E"));
        }
        finally
        {
            _isSubmitting = false;
            _loading.IsVisible = _loading.IsRunning = false;
            _submit.IsEnabled = true;
        }
    }

    private async void OnResendClicked(object? sender, EventArgs e)
    {
        if (_isSubmitting || string.IsNullOrWhiteSpace(_pendingUserId)) return;
        _isSubmitting = true;
        _resend.IsEnabled = false;
        _loading.IsVisible = _loading.IsRunning = true;
        try
        {
            var result = await WorkspaceDialogs.RunWithLoadingAsync(
                "Đang gửi lại lời mời…",
                () => _management.ResendInvitationAsync(_pendingUserId));
            SetStatus(result.Message, result.EmailSent ? Color.FromArgb("#1B5E20") : Color.FromArgb("#A04B00"));
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, Color.FromArgb("#B3261E"));
        }
        finally
        {
            _isSubmitting = false;
            _resend.IsEnabled = true;
            _loading.IsVisible = _loading.IsRunning = false;
        }
    }

    private void SetStatus(string message, Color color)
    {
        _status.Text = message;
        _status.TextColor = color;
        _status.IsVisible = true;
    }

    private async Task GoBackAsync()
    {
        if (Navigation.NavigationStack.Count > 1)
            await Navigation.PopAsync();
    }

    protected override bool OnBackButtonPressed()
    {
        _ = GoBackAsync();
        return true;
    }
}
