using IGMS.Persistence;
using IGMS.WebAdmin.Models;
using Microsoft.EntityFrameworkCore;
namespace IGMS.WebAdmin.Services;
public class AdminDeviceService(IGMSDbContext db, IConfiguration config)
{
    public int OfflineAfterSeconds => Math.Clamp(config.GetValue<int?>("DeviceMonitoring:OfflineAfterSeconds") ?? 300, 30, 86400);
    public async Task<List<DeviceListViewModel>> ListAsync()
    {
        var devices = await db.Devices.AsNoTracking().Where(d => !d.IsDeleted && !d.Garden.IsDeleted)
            .OrderBy(d => d.DeviceCode).Select(d => new DeviceListViewModel {
                Id = d.Id, DeviceCode = d.DeviceCode, DeviceType = d.DeviceType ?? "Chưa xác định", Status = d.Status,
                GardenId = d.GardenId, AssignedGardenName = d.Garden.Name, FirmwareVersion = d.FirmwareVersion,
                Description = d.Description, ParcelId = d.ParcelId,
                LastReceivedAt = db.TelemetryLogs.Where(t => t.DeviceId == d.DeviceCode && t.GardenId == d.GardenId && !t.IsDeleted && t.DataSource == "Device").Max(t => (DateTime?)t.CreatedAt),
                LastSimulatedAt = db.TelemetryLogs.Where(t => t.DeviceId == d.DeviceCode && t.GardenId == d.GardenId && !t.IsDeleted && t.DataSource == "Simulator").Max(t => (DateTime?)t.CreatedAt)
            }).ToListAsync();
        var cutoff = DateTime.UtcNow.AddSeconds(-OfflineAfterSeconds);
        foreach (var device in devices)
            device.Status = device.Status == "Disabled" ? "Disabled" : !device.LastReceivedAt.HasValue ? "Pending" : device.LastReceivedAt >= cutoff ? "Online" : "Offline";
        return devices;
    }
}
