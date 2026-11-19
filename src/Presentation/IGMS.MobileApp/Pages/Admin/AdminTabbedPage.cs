using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public class AdminTabbedPage : RoleWorkspacePage
{
    public AdminTabbedPage(AuthService authService, FarmerService farmerService, TelemetryHubService telemetryHub)
        : base(authService, farmerService, telemetryHub, "Quản trị hệ thống", CreateTabs(farmerService))
    {
    }

    private static IReadOnlyList<WorkspaceTab> CreateTabs(FarmerService farmerService)
    {
        var management = new ManagementService(farmerService);
        return
        [
            new WorkspaceTab("📊", "Tổng quan", new AdminOverviewPage(management)),
            new WorkspaceTab("🌿", "Vườn", new CollectionPage<GardenSummary>("Tất cả vườn", management.GetGardensAsync, g => (g.Name, $"{g.Location ?? "Chưa có vị trí"} · {g.ParcelCount} lô"))),
            new WorkspaceTab("📡", "Thiết bị", new CollectionPage<ManagedDevice>("Tất cả thiết bị", management.GetDevicesAsync, d => (d.DeviceCode, $"{d.DeviceType ?? "Thiết bị"} · {d.Status}"))),
            new WorkspaceTab("👤", "Tài khoản", new AdminAccountPage(management))
        ];
    }
}

