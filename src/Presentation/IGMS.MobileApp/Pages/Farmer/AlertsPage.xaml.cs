using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public partial class AlertsPage : ContentPage
{
    private readonly FarmerService _farmerService;
    public AlertsPage(FarmerService farmerService) { InitializeComponent(); _farmerService = farmerService; }
    protected override async void OnAppearing() { base.OnAppearing(); await LoadAsync(); }
    private async Task LoadAsync() { try { AlertsList.ItemsSource = await _farmerService.GetAlertsAsync(); } catch (Exception ex) { await DisplayAlert("Cảnh báo", ex.Message, "Đóng"); } }
    private async void OnRefreshClicked(object sender, EventArgs e) => await LoadAsync();
    private async void OnAcknowledgeClicked(object sender, EventArgs e)
    {
        try { await _farmerService.AcknowledgeAlertAsync(Convert.ToInt64(((Button)sender).CommandParameter)); await LoadAsync(); }
        catch (Exception ex) { await DisplayAlert("Không thể cập nhật", ex.Message, "Đóng"); }
    }
}
