using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

public sealed class FarmManagerTabbedPage : TabbedPage
{
    public FarmManagerTabbedPage(FarmerService farmerService)
    {
        var management = new ManagementService(farmerService);
        Title = "IGMS Quản lý vườn";
        Children.Add(new CollectionPage<GardenSummary>("Vườn quản lý", management.GetGardensAsync, g => (g.Name, $"{g.Location ?? "Chưa có vị trí"} · {g.ParcelCount} lô")) { Title = "Vườn" });
        Children.Add(new CollectionPage<ParcelSummary>("Lô canh tác", management.GetParcelsAsync, p => (p.Name, $"{p.GardenName} · {p.CultivationStatus} · {p.AreaSquareMeters?.ToString("N0") ?? "--"} m²")) { Title = "Lô" });
        Children.Add(new CollectionPage<ManagedDevice>("Thiết bị", management.GetDevicesAsync, d => (d.DeviceCode, $"{d.DeviceType ?? "Thiết bị"} · {d.Status}")) { Title = "Thiết bị" });
        Children.Add(new CollectionPage<TelemetryReading>("Dữ liệu cảm biến mới nhất", management.GetLatestTelemetryAsync, t => (t.DeviceId, $"Đất {t.SoilMoisture:F1}% · {t.AirTemp:F1}°C · {t.AirHumidity:F1}%")) { Title = "Dữ liệu" });
        Children.Add(new ManagerIrrigationPage(management, farmerService) { Title = "Tưới" });
    }
}

