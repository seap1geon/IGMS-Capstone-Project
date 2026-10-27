using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public partial class MainPage : ContentPage
{
    private readonly AuthService _authService;
    private readonly TelemetryService _telemetryService;

    public MainPage(AuthService authService, TelemetryService telemetryService)
    {
        InitializeComponent();
        _authService = authService;
        _telemetryService = telemetryService;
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
            await _authService.LoginAsync(EmailEntry.Text.Trim(), PasswordEntry.Text);
            PasswordEntry.Text = string.Empty;
            await Navigation.PushAsync(new DashboardPage(_telemetryService));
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
