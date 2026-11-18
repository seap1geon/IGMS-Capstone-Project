using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public partial class AlertsPage : ContentPage
{
    private readonly FarmerService _farmerService;

    public AlertsPage(FarmerService farmerService)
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
            var alerts = await _farmerService.GetAlertsAsync();
            AlertsList.ItemsSource = alerts;
            SummaryLabel.Text = alerts.Count == 0 ? "Không có sự cố cần xử lý" : $"{alerts.Count} cảnh báo chưa được xác nhận";
        }
        catch (Exception ex)
        {
            await (Application.Current?.MainPage ?? this).DisplayAlert("Cảnh báo", ex.Message, "Đóng");
        }
        finally
        {
            PageRefresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object sender, EventArgs e) => await LoadAsync();

    private async void OnAcknowledgeClicked(object sender, EventArgs e)
    {
        var id = Convert.ToInt64(((Button)sender).CommandParameter);
        if (!await (Application.Current?.MainPage ?? this).DisplayAlert("Xác nhận cảnh báo", "Bạn đã kiểm tra hoặc xử lý cảnh báo này?", "Xác nhận", "Hủy"))
        {
            return;
        }

        try
        {
            await _farmerService.AcknowledgeAlertAsync(id);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await (Application.Current?.MainPage ?? this).DisplayAlert("Không thể cập nhật", ex.Message, "Đóng");
        }
    }
}
