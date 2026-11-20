using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public sealed class FarmManagerWorkspacePage : RoleWorkspacePage
{
    public FarmManagerWorkspacePage(AuthService authService, FarmerService farmerService)
        : base(authService, farmerService, "🌿 IGMS SMART FARM", "Quản lý Vườn sâm Ngọc Linh")
    {
        var management = new ManagementService(farmerService);
        var api = FarmManagerApi.Resolve(authService);

        // Android: khi bàn phím mở, thu nhỏ vùng hiển thị (thay vì đẩy cả trang lên) để vẫn cuộn được tới các ô nhập phía dưới.
        if (Application.Current is { } application)
        {
            Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.Application.UseWindowSoftInputModeAdjust(
                application.On<Microsoft.Maui.Controls.PlatformConfiguration.Android>(),
                Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.WindowSoftInputModeAdjust.Resize);
        }

        var overviewView = new FarmOverviewPage(management);
        var gardensView = new FarmGardensPage(management);
        var parcelsView = new FarmParcelsPage(management);
        var devicesView = new FarmDevicesPage(management);
        var irrigationView = new FarmIrrigationPage(api);
        var moreView = new FarmMorePage(api, management);

        InitializeTabs([
            new WorkspaceTab("📊", "Tổng quan", overviewView, () => overviewView.RefreshDataAsync()),
            new WorkspaceTab("🌿", "Vườn", gardensView, () => gardensView.RefreshDataAsync()),
            new WorkspaceTab("🌱", "Lô", parcelsView, () => parcelsView.RefreshDataAsync()),
            new WorkspaceTab("📡", "Thiết bị", devicesView, () => devicesView.RefreshDataAsync()),
            new WorkspaceTab("💧", "Tưới", irrigationView, () => irrigationView.RefreshDataAsync()),
            new WorkspaceTab("☰", "Thêm", moreView, () => moreView.RefreshDataAsync())
        ]);
    }

    public FarmManagerWorkspacePage(FarmerService farmerService)
        : this(IPlatformApplication.Current?.Services.GetService<AuthService>() ?? new AuthService(new HttpClient()), farmerService)
    {
    }
}
