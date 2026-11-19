using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public class FarmerTabbedPage : RoleWorkspacePage
{
    public FarmerTabbedPage(AuthService authService, FarmerService farmerService, TelemetryHubService telemetryHub)
        : base(authService, farmerService, telemetryHub, "Không gian người trồng", CreateTabs(farmerService, telemetryHub))
    {
    }

    private static IReadOnlyList<WorkspaceTab> CreateTabs(FarmerService farmerService, TelemetryHubService telemetryHub) =>
    [
        new WorkspaceTab("📊", "Tổng quan", new DashboardPage(farmerService, telemetryHub)),
        new WorkspaceTab("📡", "Thiết bị", new DevicesPage(farmerService, telemetryHub)),
        new WorkspaceTab("🔔", "Cảnh báo", new AlertsPage(farmerService)),
        new WorkspaceTab("📈", "Báo cáo", new ReportsPage(farmerService)),
        new WorkspaceTab("📖", "Nhật ký", new JournalsPage(farmerService))
    ];
}
