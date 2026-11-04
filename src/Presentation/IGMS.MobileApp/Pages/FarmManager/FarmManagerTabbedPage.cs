using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public sealed class FarmManagerTabbedPage : TabbedPage
{
    public FarmManagerTabbedPage(FarmerService farmerService)
    {
        var management = new ManagementService(farmerService);
        Title = "IGMS Quản Lý Vườn Sâm";
        BarBackgroundColor = Color.FromArgb("#1B5E20");
        BarTextColor = Colors.White;
        SelectedTabColor = Color.FromArgb("#C8E6C9");
        UnselectedTabColor = Color.FromArgb("#81C784");

        Children.Add(new ContentPage { Title = "Vườn Sâm", Content = new FarmGardensPage(management) });
        Children.Add(new ContentPage { Title = "Lô Sâm", Content = new FarmParcelsPage(management) });
        Children.Add(new ContentPage { Title = "Thiết Bị", Content = new FarmDevicesPage(management) });
        Children.Add(new ContentPage { Title = "Vi Khí Hậu", Content = new FarmTelemetryPage(management) });
        Children.Add(new ContentPage { Title = "Tưới Sâm", Content = new FarmIrrigationPage(management) });
    }
}
