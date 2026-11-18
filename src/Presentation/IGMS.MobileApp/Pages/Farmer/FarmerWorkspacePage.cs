using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public sealed class FarmerWorkspacePage : RoleWorkspacePage
{
    public FarmerWorkspacePage(AuthService authService, FarmerService farmerService)
        : base(authService, farmerService, "🌿 IGMS FIELD", "Trung tâm canh tác thông minh Nhà Nông")
    {
        var dashboardPage = new DashboardPage(farmerService);
        var devicesPage = new DevicesPage(farmerService);
        var alertsPage = new AlertsPage(farmerService);
        var reportsPage = new ReportsPage(farmerService);
        var journalsPage = new JournalsPage(farmerService);

        InitializeTabs([
            new WorkspaceTab("📊", "Tổng quan", ExtractContent(dashboardPage), () => dashboardPage.OnTabSelectedAsync()),
            new WorkspaceTab("📡", "Thiết bị", ExtractContent(devicesPage), () => devicesPage.OnTabSelectedAsync()),
            new WorkspaceTab("🔔", "Cảnh báo", ExtractContent(alertsPage), () => alertsPage.OnTabSelectedAsync()),
            new WorkspaceTab("📈", "Báo cáo", ExtractContent(reportsPage), () => reportsPage.OnTabSelectedAsync()),
            new WorkspaceTab("📝", "Nhật ký", ExtractContent(journalsPage), () => journalsPage.OnTabSelectedAsync())
        ]);
    }

    public FarmerWorkspacePage(FarmerService farmerService)
        : this(IPlatformApplication.Current?.Services.GetService<AuthService>() ?? new AuthService(new HttpClient()), farmerService)
    {
    }
}
