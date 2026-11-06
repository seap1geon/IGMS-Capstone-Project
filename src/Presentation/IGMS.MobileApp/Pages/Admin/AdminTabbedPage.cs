using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public sealed class AdminTabbedPage : RoleTabbedPage
{
    public AdminTabbedPage(AuthService authService, FarmerService farmerService)
        : base(authService, farmerService)
    {
        var management = new ManagementService(farmerService);
        Children.Add(new AdminOverviewPage(management) { Title = "Tổng quan" });
        Children.Add(new CollectionPage<GardenSummary>("Tất cả vườn", management.GetGardensAsync, g => (g.Name, $"{g.Location ?? "Chưa có vị trí"} · {g.ParcelCount} lô")) { Title = "Vườn" });
        Children.Add(new CollectionPage<ManagedDevice>("Tất cả thiết bị", management.GetDevicesAsync, d => (d.DeviceCode, $"{d.DeviceType ?? "Thiết bị"} · {d.Status}")) { Title = "Thiết bị" });
        Children.Add(new CollectionPage<TelemetryReading>("Dữ liệu cảm biến mới nhất", management.GetLatestTelemetryAsync, t => (t.DeviceId, $"Vườn #{t.GardenId} · Đất {t.SoilMoisture:F1}% · {t.AirTemp:F1}°C")) { Title = "Dữ liệu" });
        Children.Add(new AdminAccountPage(management) { Title = "Tài khoản" });
    }
}

