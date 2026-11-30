using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public sealed class MainPage : ContentPage
{
    private readonly AuthService _authService;
    private readonly FarmerService _farmerService;
    private readonly TelemetryHubService _telemetryHub;
    private readonly Entry EmailEntry;
    private readonly Entry PasswordEntry;
    private readonly Label ErrorLabel;
    private readonly Button LoginButton;
    private readonly ActivityIndicator LoadingIndicator;

    public MainPage(AuthService authService, FarmerService farmerService, TelemetryHubService telemetryHub)
    {
        _authService = authService;
        _farmerService = farmerService;
        _telemetryHub = telemetryHub;
        NavigationPage.SetHasNavigationBar(this, false);
        Shell.SetNavBarIsVisible(this, false);

        EmailEntry = new Entry { Placeholder = "Email", Keyboard = Keyboard.Email };
        PasswordEntry = new Entry { Placeholder = "Mật khẩu", IsPassword = true };
        ErrorLabel = new Label { IsVisible = false, TextColor = Color.FromArgb("#B3261E") };
        LoginButton = new Button { Text = "Đăng nhập", BackgroundColor = Color.FromArgb("#2E7D32"), TextColor = Colors.White };
        LoginButton.Clicked += OnLoginClicked;
        LoadingIndicator = new ActivityIndicator { IsVisible = false, IsRunning = false, Color = Color.FromArgb("#2E7D32") };

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(28, 72, 28, 28),
                Spacing = 16,
                Children =
                {
                    new Label { Text = "IGMS", FontSize = 40, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#2E7D32") },
                    new Label { Text = "Đăng nhập để theo dõi vườn sâm của bạn.", FontSize = 18, TextColor = Color.FromArgb("#555555") },
                    EmailEntry, PasswordEntry, ErrorLabel, LoginButton, LoadingIndicator
                }
            }
        };
    }

    private async void OnLoginClicked(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(EmailEntry.Text) || string.IsNullOrWhiteSpace(PasswordEntry.Text))
        {
            ShowError("Vui lòng nhập đầy đủ Email và Mật khẩu.");
            return;
        }

        SetLoading(true);
        try
        {
            var auth = await _authService.LoginAsync(EmailEntry.Text.Trim(), PasswordEntry.Text);
            PasswordEntry.Text = string.Empty;
            var role = auth.User?.Roles.FirstOrDefault();
            Page workspace = role switch
            {
                "SystemAdmin" => new AdminTabbedPage(_authService, _farmerService, _telemetryHub),
                "FarmManager" => new FarmManagerWorkspacePage(_farmerService, _telemetryHub),
                _ => new FarmerTabbedPage(_authService, _farmerService, _telemetryHub)
            };

            if (Application.Current != null)
            {
                Application.Current.MainPage = new NavigationPage(workspace)
                {
                    BarBackgroundColor = Color.FromArgb("#1B5E20"),
                    BarTextColor = Colors.White
                };
            }
            else if (Navigation != null)
            {
                await Navigation.PushAsync(workspace);
            }
        }
        catch (InvalidOperationException exception)
        {
            ShowError(exception.Message);
        }
        catch (HttpRequestException)
        {
            ShowError("Không thể kết nối đến máy chủ IGMS. Vui lòng đảm bảo Web API đang chạy.");
        }
        catch (Exception ex)
        {
            ShowError($"Đăng nhập không thành công: {ex.Message}");
        }
        finally
        {
            SetLoading(false);
        }
    }

    private void SetLoading(bool isLoading)
    {
        LoginButton.IsEnabled = !isLoading;
        LoadingIndicator.IsVisible = isLoading;
        LoadingIndicator.IsRunning = isLoading;
    }

    private void ShowError(string message)
    {
        ErrorLabel.Text = message;
        ErrorLabel.IsVisible = true;
    }
}

