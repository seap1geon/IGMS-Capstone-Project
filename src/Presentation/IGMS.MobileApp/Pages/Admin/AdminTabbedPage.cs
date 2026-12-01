using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public class AdminTabbedPage : RoleWorkspacePage
{
    public AdminTabbedPage(AuthService authService, FarmerService farmerService, TelemetryHubService telemetryHub)
        : base(authService, farmerService, telemetryHub, "Quản trị hệ thống", CreateTabs(farmerService), showNotificationSettings: false)
    {
    }

    private static IReadOnlyList<WorkspaceTab> CreateTabs(FarmerService farmerService)
    {
        var management = new ManagementService(farmerService);
        return
        [
            new WorkspaceTab("📊", "Tổng quan", new AdminOverviewPage(management)),
            new WorkspaceTab("🌿", "Vườn", new AdminGardensPage(management)),
            new WorkspaceTab("📡", "Thiết bị", new AdminDevicesPage(management)),
            new WorkspaceTab("👥", "Nhân sự", new AdminStaffPage(management)),
            new WorkspaceTab("👤", "Tài khoản", new AdminAccountPage(management))
        ];
    }
}

