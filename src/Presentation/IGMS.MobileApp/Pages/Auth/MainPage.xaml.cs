using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public partial class MainPage : ContentPage
{
    private readonly AuthService _authService;
    private readonly FarmerService _farmerService;

    public MainPage(AuthService authService, FarmerService farmerService)
    {
        InitializeComponent();
        _authService = authService;
        _farmerService = farmerService;
        NavigationPage.SetHasNavigationBar(this, false);
    }

    private async void OnLoginClicked(object sender, EventArgs e)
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
                "SystemAdmin" => new AdminTabbedPage(_farmerService),
                "FarmManager" => new FarmManagerWorkspacePage(_farmerService),
                _ => new FarmerTabbedPage(_farmerService)
            };

            if (Application.Current != null)
            {
                Application.Current.MainPage = (workspace is TabbedPage)
                    ? workspace
                    : new NavigationPage(workspace)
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
