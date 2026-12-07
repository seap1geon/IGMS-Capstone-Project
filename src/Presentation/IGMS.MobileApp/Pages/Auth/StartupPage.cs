using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public sealed class StartupPage : ContentPage
{
    private readonly AuthService _auth;
    private readonly FarmerService _farmer;
    private readonly TelemetryHubService _telemetry;
    private readonly MainPage _loginPage;
    private readonly ActivityIndicator _spinner;
    private readonly Label _message;
    private readonly Button _retry;
    private readonly Button _continueToLogin;
    private bool _restoreInProgress;
    private bool _restoreSucceeded;

    public StartupPage(AuthService auth, FarmerService farmer, TelemetryHubService telemetry, MainPage loginPage)
    {
        _auth = auth;
        _farmer = farmer;
        _telemetry = telemetry;
        _loginPage = loginPage;
        NavigationPage.SetHasNavigationBar(this, false);

        BackgroundColor = Color.FromArgb("#F6F9F6");
        _spinner = new ActivityIndicator
        {
            IsRunning = true,
            Color = Color.FromArgb("#2E7D32"),
            WidthRequest = 40,
            HeightRequest = 40,
            HorizontalOptions = LayoutOptions.Center
        };
        _message = new Label
        {
            Text = "Checking your session…",
            FontSize = 15,
            HorizontalTextAlignment = TextAlignment.Center,
            TextColor = Color.FromArgb("#66756B")
        };
        _retry = new Button
        {
            Text = "Try again",
            IsVisible = false,
            BackgroundColor = Color.FromArgb("#2E7D32"),
            TextColor = Colors.White,
            CornerRadius = 10
        };
        _retry.Clicked += async (_, _) => await RestoreSessionAsync();
        _continueToLogin = new Button
        {
            Text = "Continue to sign in",
            IsVisible = false,
            BackgroundColor = Colors.Transparent,
            TextColor = Color.FromArgb("#2E7D32")
        };
        _continueToLogin.Clicked += (_, _) => ShowLogin();

        MobileThemeStyler.BindThemeColor(this, BackgroundColorProperty, Color.FromArgb("#F6F9F6"), Color.FromArgb("#121812"));
        MobileThemeStyler.BindThemeColor(_spinner, ActivityIndicator.ColorProperty, Color.FromArgb("#2E7D32"), Color.FromArgb("#80C784"));
        MobileThemeStyler.BindThemeColor(_message, Label.TextColorProperty, Color.FromArgb("#66756B"), Color.FromArgb("#AAB8AB"));
        MobileThemeStyler.BindThemeColor(_retry, Button.BackgroundColorProperty, Color.FromArgb("#2E7D32"), Color.FromArgb("#2E7D32"));
        MobileThemeStyler.BindThemeColor(_continueToLogin, Button.TextColorProperty, Color.FromArgb("#2E7D32"), Color.FromArgb("#A5D6A7"));

        Content = new Grid
        {
            Padding = new Thickness(32),
            Children =
            {
                new VerticalStackLayout
                {
                    Spacing = 14,
                    VerticalOptions = LayoutOptions.Center,
                    HorizontalOptions = LayoutOptions.Center,
                    Children =
                    {
                        new Label
                        {
                            Text = "🌿 IGMS SMART FARM",
                            FontSize = 22,
                            FontAttributes = FontAttributes.Bold,
                            HorizontalTextAlignment = TextAlignment.Center,
                            TextColor = Color.FromArgb("#2E7D32")
                        },
                        _spinner,
                        _message,
                        _retry,
                        _continueToLogin
                    }
                }
            }
        };
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (!_restoreSucceeded) _ = RestoreSessionAsync();
    }

    private async Task RestoreSessionAsync()
    {
        if (_restoreInProgress || _restoreSucceeded) return;
        _restoreInProgress = true;
        _spinner.IsVisible = true;
        _spinner.IsRunning = true;
        _message.Text = "Checking your session…";
        _retry.IsVisible = false;
        _continueToLogin.IsVisible = false;

        try
        {
            var user = await _auth.RestoreSessionAsync();
            if (user is null)
            {
                ShowLogin();
                return;
            }

            var workspace = WorkspacePageFactory.Create(user.Roles.FirstOrDefault(), _auth, _farmer, _telemetry);
            var navigation = MobileNavigation.CreateRoot(workspace);
            _restoreSucceeded = true;
            Application.Current!.MainPage = navigation;
        }
        catch (Exception)
        {
            _spinner.IsRunning = false;
            _spinner.IsVisible = false;
            _message.Text = "We couldn’t check your saved session. Check your connection and try again.";
            _retry.IsVisible = true;
            _continueToLogin.IsVisible = true;
        }
        finally
        {
            _restoreInProgress = false;
        }
    }

    private void ShowLogin()
    {
        _restoreSucceeded = true;
        Application.Current!.MainPage = MobileNavigation.CreateRoot(_loginPage);
    }
}

internal static class WorkspacePageFactory
{
    public static Page Create(string? role, AuthService auth, FarmerService farmer, TelemetryHubService telemetry)
    {
        var notifications = IPlatformApplication.Current?.Services.GetRequiredService<NotificationHubService>()
            ?? throw new InvalidOperationException("NotificationHubService is not registered in the application services.");
        return role switch
        {
            "SystemAdmin" => new AdminTabbedPage(auth, farmer, telemetry),
            "FarmManager" => new FarmManagerWorkspacePage(farmer, telemetry, notifications),
            "Farmer" => new FarmerTabbedPage(auth, farmer, telemetry, notifications),
            _ => throw new InvalidOperationException("This account does not have a supported mobile role.")
        };
    }
}

internal static class MobileNavigation
{
    public static NavigationPage CreateRoot(Page page)
    {
        var navigation = new NavigationPage(page)
        {
            BarBackgroundColor = Color.FromArgb("#1B5E20"),
            BarTextColor = Colors.White
        };
        MobileThemeStyler.TrackNavigation(navigation);
        return navigation;
    }

    public static async Task ShowLoginAsync(AuthService auth, FarmerService farmer, TelemetryHubService telemetry)
    {
        var login = new MainPage(auth, farmer, telemetry);
        MobileThemeStyler.Apply(login);

        if (Application.Current?.MainPage is NavigationPage navigation && navigation.Navigation.NavigationStack.FirstOrDefault() is { } root)
        {
            navigation.Navigation.InsertPageBefore(login, root);
            await navigation.PopToRootAsync(animated: false);
            return;
        }

        if (Application.Current is not null)
            Application.Current.MainPage = CreateRoot(login);
    }
}
