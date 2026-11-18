using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public partial class ReportsPage : ContentPage
{
    private readonly FarmerService _farmerService;

    public ReportsPage(FarmerService farmerService)
    {
        InitializeComponent();
        _farmerService = farmerService;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    public async Task LoadAsync()
    {
        try
        {
            var report = await _farmerService.GetReportSummaryAsync();
            PeriodLabel.Text = $"{report.PeriodStartUtc.ToLocalTime():dd/MM/yyyy} – {report.PeriodEndUtc.ToLocalTime():dd/MM/yyyy}";
            TelemetryCountLabel.Text = $"{report.TelemetryCount:N0} bản ghi cảm biến được tổng hợp trong kỳ này.";
            TemperatureLabel.Text = report.AverageAirTemperature is null ? "--" : $"{report.AverageAirTemperature:F1}°C";
            SoilLabel.Text = report.AverageSoilMoisture is null ? "--" : $"{report.AverageSoilMoisture:F1}%";
            HumidityLabel.Text = report.AverageAirHumidity is null ? "--" : $"{report.AverageAirHumidity:F1}%";
            QualityLabel.Text = report.SensorDataQuality is null ? "--" : $"{report.SensorDataQuality:F1}%";
            AlertsLabel.Text = report.AlertCount.ToString();
            AcknowledgedLabel.Text = $"{report.AcknowledgedAlertCount}/{report.AlertCount} đã xác nhận";
            CommandsLabel.Text = report.SuccessfulCommandCount.ToString();
        }
        catch (Exception ex)
        {
            await (Application.Current?.MainPage ?? this).DisplayAlert("Báo cáo", ex.Message, "Đóng");
        }
        finally
        {
            PageRefresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object sender, EventArgs e) => await LoadAsync();
}
