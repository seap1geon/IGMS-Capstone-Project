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
    }

    private async void OnLoginClicked(object sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(EmailEntry.Text) || string.IsNullOrWhiteSpace(PasswordEntry.Text))
        {
            ShowError("Enter both your email and password.");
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
                "FarmManager" => new FarmManagerTabbedPage(_farmerService),
                _ => new FarmerTabbedPage(_farmerService)
            };
            await Navigation.PushAsync(workspace);
        }
        catch (InvalidOperationException exception)
        {
            ShowError(exception.Message);
        }
        catch (HttpRequestException)
        {
            ShowError("Cannot reach the IGMS API. Confirm that the Web API is running.");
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
        ErrorLabel.IsVisible = false;
    }

    private void ShowError(string message)
    {
        ErrorLabel.Text = message;
        ErrorLabel.IsVisible = true;
    }
}
