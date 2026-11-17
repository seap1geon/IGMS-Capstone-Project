using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public sealed class AdminTabbedPage : RoleWorkspacePage
{
    public AdminTabbedPage(AuthService authService, FarmerService farmerService)
        : base(authService, farmerService, "Quản trị hệ thống", CreateTabs(farmerService))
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
            new WorkspaceTab("🌤️", "Dữ liệu", new CollectionPage<TelemetryReading>("Dữ liệu cảm biến mới nhất", management.GetLatestTelemetryAsync, t => (t.DeviceId, $"Vườn #{t.GardenId} · Đất {t.SoilMoisture:F1}% · {t.AirTemp:F1}°C"))),
            new WorkspaceTab("👤", "Tài khoản", new AdminAccountPage(management))
        ];
    }
}

