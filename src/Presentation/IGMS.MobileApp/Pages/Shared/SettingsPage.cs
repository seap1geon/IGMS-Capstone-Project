using IGMS.MobileApp.Services;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public sealed class SettingsPage : ContentPage
{
    private readonly AuthService _auth;
    private readonly FarmerService _farmer;
    private readonly TelemetryHubService _telemetry;
    private readonly PushRegistrationService _push;
    private readonly Switch _darkMode;
    private readonly VerticalStackLayout _userInformation;
    private bool _loadingUserInformation;
    private bool _loadedUserInformation;

    public SettingsPage(AuthService auth, FarmerService farmer, TelemetryHubService telemetry, PushRegistrationService push, bool showNotificationSettings)
    {
        _auth = auth;
        _farmer = farmer;
        _telemetry = telemetry;
        _push = push;
        Title = "Settings";
        MobileThemeStyler.BindThemeColor(this, BackgroundColorProperty, Color.FromArgb("#F6F9F6"), Color.FromArgb("#121812"));
        _userInformation = new VerticalStackLayout { Spacing = 12 };
        ShowUserInformationLoading();
        _darkMode = new Switch { IsToggled = Preferences.Default.Get("igms-dark-mode", false), VerticalOptions = LayoutOptions.Center };
        MobileThemeStyler.BindThemeColor(_darkMode, Switch.OnColorProperty, Color.FromArgb("#2E7D32"), Color.FromArgb("#80C784"));
        MobileThemeStyler.BindThemeColor(_darkMode, Switch.ThumbColorProperty, Colors.White, Color.FromArgb("#D6E4D7"));
        _darkMode.Toggled += OnDarkModeToggled;

        var settings = new VerticalStackLayout { Spacing = 14 };
        settings.Children.Add(CreateRow("◐", "Dark mode", "Use a dark appearance", _darkMode));
        if (showNotificationSettings)
        {
            var notifications = new Switch { IsToggled = Preferences.Default.Get("igms-notifications-enabled", true), VerticalOptions = LayoutOptions.Center };
            MobileThemeStyler.BindThemeColor(notifications, Switch.OnColorProperty, Color.FromArgb("#2E7D32"), Color.FromArgb("#80C784"));
            MobileThemeStyler.BindThemeColor(notifications, Switch.ThumbColorProperty, Colors.White, Color.FromArgb("#D6E4D7"));
            notifications.Toggled += OnNotificationsToggled;
            settings.Children.Add(CreateRow("♧", "Notifications", "Receive garden alert notifications", notifications));
        }

        var logout = new Button
        {
            Text = "Log out",
            BackgroundColor = Color.FromArgb("#B3261E"),
            TextColor = Colors.White,
            FontAttributes = FontAttributes.Bold,
            Margin = new Thickness(0, 8, 0, 0),
            CornerRadius = 14,
            HeightRequest = 52
        };
        logout.Clicked += async (_, _) => await LogoutAsync();

        var header = new VerticalStackLayout
        {
            Spacing = 4,
            Margin = new Thickness(0, 4, 0, 12),
            Children =
            {
                new Label { Text = "Settings", FontSize = 28, FontAttributes = FontAttributes.Bold },
                new Label { Text = "Make IGMS work the way you prefer.", FontSize = 14 }
            }
        };
        MobileThemeStyler.BindThemeColor((Label)header.Children[0], Label.TextColorProperty, Color.FromArgb("#24352A"), Color.FromArgb("#F0F5F0"));
        MobileThemeStyler.BindThemeColor((Label)header.Children[1], Label.TextColorProperty, Color.FromArgb("#66756B"), Color.FromArgb("#AAB8AB"));

        var content = new VerticalStackLayout
        {
            Padding = new Thickness(20, 24),
            Spacing = 16,
            Children = { header, _userInformation, settings, logout }
        };
        Content = new ScrollView { Content = content };
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (!_loadedUserInformation) _ = LoadUserInformationAsync();
    }

    private async Task LoadUserInformationAsync()
    {
        if (_loadingUserInformation) return;
        _loadingUserInformation = true;
        ShowUserInformationLoading();
        try
        {
            var user = await _farmer.GetForRoleAsync<IGMS.MobileApp.Models.UserInfo>("api/Auth/me");
            ShowUserInformation(user);
            _loadedUserInformation = true;
        }
        catch (Exception)
        {
            ShowUserInformationError();
        }
        finally
        {
            _loadingUserInformation = false;
        }
    }

    private void ShowUserInformationLoading()
    {
        _userInformation.Children.Clear();
        _userInformation.Children.Add(CreateSectionHeading("Your account"));
        var loading = new HorizontalStackLayout
        {
            Spacing = 10,
            Children =
            {
                new ActivityIndicator { IsRunning = true, IsVisible = true, Color = Color.FromArgb("#2E7D32"), VerticalOptions = LayoutOptions.Center },
                CreateInfoValue("Loading your account information…")
            }
        };
        _userInformation.Children.Add(CreateInfoCard(loading));
    }

    private void ShowUserInformation(IGMS.MobileApp.Models.UserInfo user)
    {
        _userInformation.Children.Clear();
        _userInformation.Children.Add(CreateSectionHeading("Your account"));
        _userInformation.Children.Add(CreateInfoCard(
            CreateInfoField("Full name", string.IsNullOrWhiteSpace(user.FullName) ? "Not provided" : user.FullName),
            CreateInfoField("Email address", string.IsNullOrWhiteSpace(user.Email) ? "Not provided" : user.Email)));

        var roles = user.Roles.Count == 0
            ? "No role assigned"
            : string.Join(", ", user.Roles.Select(FormatRole));
        _userInformation.Children.Add(CreateSectionHeading("Role and access"));
        _userInformation.Children.Add(CreateInfoCard(CreateInfoField("Account role", roles)));
    }

    private void ShowUserInformationError()
    {
        _userInformation.Children.Clear();
        _userInformation.Children.Add(CreateSectionHeading("Your account"));
        var retry = new Button
        {
            Text = "Try again",
            BackgroundColor = Color.FromArgb("#E8F5E9"),
            TextColor = Color.FromArgb("#1B5E20"),
            FontAttributes = FontAttributes.Bold,
            CornerRadius = 12,
            MinimumHeightRequest = 44,
            HorizontalOptions = LayoutOptions.Start
        };
        retry.Clicked += async (_, _) =>
        {
            _loadedUserInformation = false;
            await LoadUserInformationAsync();
        };
        _userInformation.Children.Add(CreateInfoCard(
            CreateInfoValue("Account information is unavailable. Check your connection and try again."), retry));
    }

    private static Label CreateSectionHeading(string title)
    {
        var label = new Label { Text = title, FontSize = 17, FontAttributes = FontAttributes.Bold };
        MobileThemeStyler.BindThemeColor(label, Label.TextColorProperty, Color.FromArgb("#24352A"), Color.FromArgb("#F0F5F0"));
        return label;
    }

    private static Border CreateInfoCard(params View[] items)
    {
        var content = new VerticalStackLayout { Spacing = 12 };
        foreach (var item in items)
        {
            if (content.Children.Count > 0)
            {
                var divider = new BoxView { HeightRequest = 1 };
                MobileThemeStyler.BindThemeColor(divider, BoxView.ColorProperty, Color.FromArgb("#E0EAE0"), Color.FromArgb("#3A493D"));
                content.Children.Add(divider);
            }
            content.Children.Add(item);
        }

        var card = new Border
        {
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            StrokeThickness = 1,
            Padding = new Thickness(16),
            Content = content
        };
        MobileThemeStyler.BindThemeColor(card, Border.BackgroundColorProperty, Colors.White, Color.FromArgb("#202920"));
        return card;
    }

    private static View CreateInfoField(string label, string value)
    {
        var title = new Label { Text = label, FontSize = 12, FontAttributes = FontAttributes.Bold };
        var detail = CreateInfoValue(value);
        MobileThemeStyler.BindThemeColor(title, Label.TextColorProperty, Color.FromArgb("#66756B"), Color.FromArgb("#AAB8AB"));
        return new VerticalStackLayout { Spacing = 3, Children = { title, detail } };
    }

    private static Label CreateInfoValue(string value)
    {
        var label = new Label { Text = value, FontSize = 15, LineBreakMode = LineBreakMode.WordWrap };
        MobileThemeStyler.BindThemeColor(label, Label.TextColorProperty, Color.FromArgb("#24352A"), Color.FromArgb("#F0F5F0"));
        return label;
    }

    private static string FormatRole(string role) => role switch
    {
        "SystemAdmin" => "System administrator",
        "FarmManager" => "Farm manager",
        "Farmer" => "Farmer",
        _ => role
    };

    private static Border CreateRow(string icon, string title, string subtitle, Switch toggle)
    {
        var iconLabel = new Label
        {
            Text = icon,
            FontSize = 22,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center,
            WidthRequest = 34
        };
        MobileThemeStyler.BindThemeColor(iconLabel, Label.TextColorProperty, Color.FromArgb("#2E7D32"), Color.FromArgb("#9BD4A0"));

        var titleLabel = new Label { Text = title, FontSize = 16, FontAttributes = FontAttributes.Bold };
        MobileThemeStyler.BindThemeColor(titleLabel, Label.TextColorProperty, Color.FromArgb("#24352A"), Color.FromArgb("#F0F5F0"));
        var subtitleLabel = new Label { Text = subtitle, FontSize = 13 };
        MobileThemeStyler.BindThemeColor(subtitleLabel, Label.TextColorProperty, Color.FromArgb("#66756B"), Color.FromArgb("#AAB8AB"));

        var text = new VerticalStackLayout
        {
            Spacing = 3,
            VerticalOptions = LayoutOptions.Center,
            Children = { titleLabel, subtitleLabel }
        };
        var grid = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 12,
            Children = { iconLabel, text, toggle }
        };
        Grid.SetColumn(text, 1);
        Grid.SetColumn(toggle, 2);

        var row = new Border
        {
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            StrokeThickness = 1,
            Padding = new Thickness(16, 14),
            Content = grid
        };
        MobileThemeStyler.BindThemeColor(row, Border.BackgroundColorProperty, Colors.White, Color.FromArgb("#202920"));
        return row;
    }

    private void OnDarkModeToggled(object? sender, ToggledEventArgs e)
    {
        Preferences.Default.Set("igms-dark-mode", e.Value);
        Application.Current!.UserAppTheme = e.Value ? AppTheme.Dark : AppTheme.Light;
        MobileThemeStyler.ApplyToApplication(e.Value ? AppTheme.Dark : AppTheme.Light);
    }

    private async void OnNotificationsToggled(object? sender, ToggledEventArgs e)
    {
        await WorkspaceDialogs.RunWithLoadingAsync(
            e.Value ? "Đang bật thông báo…" : "Đang tắt thông báo…",
            async () =>
            {
                Preferences.Default.Set("igms-notifications-enabled", e.Value);
                var accessToken = await _auth.GetAccessTokenAsync();
                if (string.IsNullOrWhiteSpace(accessToken)) return;
                if (e.Value) await _push.RegisterCurrentDeviceAsync();
                else await _push.UnregisterCurrentDeviceAsync(accessToken);
            });
    }

    private async Task LogoutAsync()
    {
        if (!await DisplayAlert("Log out", "Are you sure you want to log out?", "Log out", "Cancel")) return;
        await _auth.LogoutAsync();
        _ = StopTelemetrySafelyAsync();
        await MobileNavigation.ShowLoginAsync(_auth, _farmer, _telemetry);
    }

    private async Task StopTelemetrySafelyAsync()
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await _telemetry.StopAsync(timeout.Token);
        }
        catch (Exception)
        {
            // Stopping live updates must not prevent the local sign-out navigation.
        }
    }
}

public static class SettingsNavigation
{
    public static Task OpenAsync(Page source, bool showNotificationSettings)
    {
        var services = IPlatformApplication.Current?.Services
            ?? throw new InvalidOperationException("App services are unavailable.");
        var page = new SettingsPage(
            services.GetRequiredService<AuthService>(),
            services.GetRequiredService<FarmerService>(),
            services.GetRequiredService<TelemetryHubService>(),
            services.GetRequiredService<PushRegistrationService>(),
            showNotificationSettings);
        var navigation = source.Navigation;
        if (navigation is NavigationPage navigationPage)
            MobileThemeStyler.TrackNavigation(navigationPage);
        return MobileThemeStyler.PushAsync(navigation, page);
    }
}
