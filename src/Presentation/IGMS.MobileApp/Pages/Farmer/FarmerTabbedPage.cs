using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public sealed class FarmerTabbedPage : TabbedPage
{
    public FarmerTabbedPage(FarmerService farmerService)
    {
        Title = "IGMS Field";
        Children.Add(new DashboardPage(farmerService) { Title = "Tổng quan" });
        Children.Add(new DevicesPage(farmerService) { Title = "Thiết bị" });
        Children.Add(new AlertsPage(farmerService) { Title = "Cảnh báo" });
        Children.Add(new ReportsPage(farmerService) { Title = "Báo cáo" });
        Children.Add(new JournalsPage(farmerService) { Title = "Nhật ký" });
    }
}
