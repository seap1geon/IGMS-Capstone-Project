using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public partial class DashboardPage : ContentPage
{
    private readonly TelemetryService _telemetryService;
    private bool _hasLoaded;

    public DashboardPage(TelemetryService telemetryService)
    {
        InitializeComponent();
        _telemetryService = telemetryService;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!_hasLoaded)
        {
            _hasLoaded = true;
            await LoadTelemetryAsync();
        }
    }

    private async void OnRefreshClicked(object sender, EventArgs e) => await LoadTelemetryAsync();

    private async Task LoadTelemetryAsync()
    {
        StatusLabel.Text = "Loading telemetry…";

        try
        {
            var readings = await _telemetryService.GetLatestAsync();
            TelemetryList.ItemsSource = readings;
            StatusLabel.Text = readings.Count == 0
                ? "No telemetry is available for your gardens."
                : $"Updated {DateTime.Now:t}";
        }
        catch (HttpRequestException)
        {
            StatusLabel.Text = "Cannot reach the IGMS API.";
        }
        catch (InvalidOperationException exception)
        {
            StatusLabel.Text = exception.Message;
        }
    }
}
