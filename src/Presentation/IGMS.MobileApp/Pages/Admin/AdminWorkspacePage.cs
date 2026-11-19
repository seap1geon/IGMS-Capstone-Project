using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public sealed class AdminWorkspacePage : RoleWorkspacePage
{
    public AdminWorkspacePage(AuthService authService, FarmerService farmerService)
        : base(authService, farmerService, "🌿 IGMS ADMIN", "Bảng điều khiển Quản trị viên Hệ thống")
    {
        var management = new ManagementService(farmerService);

        var overviewPage = new AdminOverviewPage(management);
        var gardensPage = new CollectionPage<GardenSummary>(
            "Tất cả vườn sâm",
            management.GetGardensAsync,
            g => (g.Name, $"{g.Location ?? "Chưa có vị trí"} · {g.ParcelCount} lô canh tác"));
        var devicesPage = new CollectionPage<ManagedDevice>(
            "Tất cả thiết bị IoT",
            management.GetDevicesAsync,
            d => (d.DeviceCode, $"{d.DeviceType ?? "Thiết bị"} · {d.Status}"));
        var accountPage = new AdminAccountPage(management);
        var telemetryPage = new CollectionPage<TelemetryReading>(
            "Dữ liệu vi khí hậu mới nhất",
            management.GetLatestTelemetryAsync,
            t => (t.DeviceId, $"Vườn #{t.GardenId} · Đất {t.SoilMoisture:F1}% · KK {t.AirHumidity:F1}% · {t.AirTemp:F1}°C"));

        InitializeTabs([
            new WorkspaceTab("📊", "Dashboard", ExtractContent(overviewPage), () => overviewPage.LoadAsync()),
            new WorkspaceTab("🌿", "Vườn sâm", ExtractContent(gardensPage), () => gardensPage.LoadAsync()),
            new WorkspaceTab("📡", "Thiết bị", ExtractContent(devicesPage), () => devicesPage.LoadAsync()),
            new WorkspaceTab("👥", "Người dùng", ExtractContent(accountPage), () => accountPage.LoadProfileAsync()),
            new WorkspaceTab("📜", "Dữ liệu", ExtractContent(telemetryPage), () => telemetryPage.LoadAsync())
        ]);
    }

    public AdminWorkspacePage(FarmerService farmerService)
        : this(IPlatformApplication.Current?.Services.GetService<AuthService>() ?? new AuthService(new HttpClient()), farmerService)
    {
    }
}
