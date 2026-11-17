using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public sealed class FarmerTabbedPage : RoleWorkspacePage
{
    public FarmerTabbedPage(AuthService authService, FarmerService farmerService)
        : base(authService, farmerService, "Không gian người trồng", CreateTabs(farmerService))
    {
    }

    private static IReadOnlyList<WorkspaceTab> CreateTabs(FarmerService farmerService) =>
    [
        new WorkspaceTab("📊", "Tổng quan", new DashboardPage(farmerService)),
        new WorkspaceTab("📡", "Thiết bị", new DevicesPage(farmerService)),
        new WorkspaceTab("🔔", "Cảnh báo", new AlertsPage(farmerService)),
        new WorkspaceTab("📈", "Báo cáo", new ReportsPage(farmerService)),
        new WorkspaceTab("📖", "Nhật ký", new JournalsPage(farmerService))
    ];
}
