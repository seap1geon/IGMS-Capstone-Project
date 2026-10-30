using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public partial class ReportsPage : ContentPage
{
    private readonly FarmerService _farmerService;
    public ReportsPage(FarmerService farmerService) { InitializeComponent(); _farmerService = farmerService; }
    protected override async void OnAppearing() { base.OnAppearing(); await LoadAsync(); }
    private async Task LoadAsync()
    {
        try
        {
            var report = await _farmerService.GetReportSummaryAsync();
            PeriodLabel.Text = "Tổng hợp dữ liệu 30 ngày gần nhất";
            TemperatureLabel.Text = report.AverageAirTemperature is null ? "--" : $"{report.AverageAirTemperature:F1}°C";
            SoilLabel.Text = report.AverageSoilMoisture is null ? "--" : $"{report.AverageSoilMoisture:F1}%";
            HumidityLabel.Text = report.AverageAirHumidity is null ? "--" : $"{report.AverageAirHumidity:F1}%";
            QualityLabel.Text = report.SensorDataQuality is null ? "--" : $"{report.SensorDataQuality:F1}%";
            AlertsLabel.Text = report.AlertCount.ToString(); CommandsLabel.Text = report.SuccessfulCommandCount.ToString();
        }
        catch (Exception ex) { await DisplayAlert("Báo cáo", ex.Message, "Đóng"); }
    }
    private async void OnRefreshClicked(object sender, EventArgs e) => await LoadAsync();
}
