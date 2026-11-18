using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public sealed class FarmManagerWorkspacePage : RoleWorkspacePage
{
    public FarmManagerWorkspacePage(AuthService authService, FarmerService farmerService)
        : base(authService, farmerService, "🌿 IGMS SMART FARM", "Quản lý Vườn sâm Ngọc Linh")
    {
        var management = new ManagementService(farmerService);

        var overviewView = new FarmOverviewPage(management);
        var gardensView = new FarmGardensPage(management);
        var parcelsView = new FarmParcelsPage(management);
        var devicesView = new FarmDevicesPage(management);
        var irrigationView = new FarmIrrigationPage(management);

        InitializeTabs([
            new WorkspaceTab("📊", "Tổng quan", overviewView, () => overviewView.RefreshDataAsync()),
            new WorkspaceTab("🌿", "Vườn sâm", gardensView, () => gardensView.RefreshDataAsync()),
            new WorkspaceTab("🌱", "Lô sâm", parcelsView, () => parcelsView.RefreshDataAsync()),
            new WorkspaceTab("📡", "Thiết bị", devicesView, () => devicesView.RefreshDataAsync()),
            new WorkspaceTab("💧", "Luật tưới", irrigationView, () => irrigationView.RefreshDataAsync())
        ]);
    }

    public FarmManagerWorkspacePage(FarmerService farmerService)
        : this(IPlatformApplication.Current?.Services.GetService<AuthService>() ?? new AuthService(new HttpClient()), farmerService)
    {
    }
}
