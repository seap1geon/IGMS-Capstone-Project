using IGMS.MobileApp.Models;

namespace IGMS.MobileApp.Services;

public sealed class ManagementService(FarmerService api)
{
    // Gardens CRUD
    public Task<List<GardenSummary>> GetGardensAsync() => api.GetForRoleAsync<List<GardenSummary>>("api/Gardens");
    public Task<GardenSummary> GetGardenByIdAsync(int id) => api.GetForRoleAsync<GardenSummary>($"api/Gardens/{id}");
    public Task CreateGardenAsync(GardenUpsertDto dto) => api.SendForRoleAsync(HttpMethod.Post, "api/Gardens", dto);
    public Task UpdateGardenAsync(int id, GardenUpsertDto dto) => api.SendForRoleAsync(HttpMethod.Put, $"api/Gardens/{id}", dto);
    public Task DeleteGardenAsync(int id) => api.SendForRoleAsync(HttpMethod.Delete, $"api/Gardens/{id}");

    // Parcels CRUD
    public Task<List<ParcelSummary>> GetParcelsAsync() => api.GetForRoleAsync<List<ParcelSummary>>("api/Parcels");
    public Task<ParcelSummary> GetParcelByIdAsync(int id) => api.GetForRoleAsync<ParcelSummary>($"api/Parcels/{id}");
    public Task CreateParcelAsync(ParcelUpsertDto dto) => api.SendForRoleAsync(HttpMethod.Post, "api/Parcels", dto);
    public Task UpdateParcelAsync(int id, ParcelUpsertDto dto) => api.SendForRoleAsync(HttpMethod.Put, $"api/Parcels/{id}", dto);
    public Task DeleteParcelAsync(int id) => api.SendForRoleAsync(HttpMethod.Delete, $"api/Parcels/{id}");

    // Devices CRUD
    public Task<List<ManagedDevice>> GetDevicesAsync() => api.GetForRoleAsync<List<ManagedDevice>>("api/Devices");
    public Task<List<ManagedDevice>> GetDevicesAsync(int? gardenId) =>
        api.GetForRoleAsync<List<ManagedDevice>>(gardenId.HasValue ? $"api/Devices?gardenId={gardenId}" : "api/Devices");
    public Task<ManagedDevice> GetDeviceByIdAsync(int id) => api.GetForRoleAsync<ManagedDevice>($"api/Devices/{id}");
    public Task CreateDeviceAsync(ManagedDevice device) => api.SendForRoleAsync(HttpMethod.Post, "api/Devices", device);
    public Task UpdateDeviceAsync(int id, ManagedDevice device) => api.SendForRoleAsync(HttpMethod.Put, $"api/Devices/{id}", device);
    public Task DeleteDeviceAsync(int id) => api.SendForRoleAsync(HttpMethod.Delete, $"api/Devices/{id}");

    // Telemetry & Device history
    // api/Telemetry/latest trả tên trường snake_case (device_id, soil_moisture...), nên đọc qua LatestTelemetryWire.
    public async Task<List<TelemetryReading>> GetLatestTelemetryAsync() =>
        (await api.GetForRoleAsync<List<LatestTelemetryWire>>("api/Telemetry/latest")).Select(item => item.ToReading()).ToList();

    // Hiển thị 100 mốc gần nhất để màn hình chi tiết thiết bị không phải vẽ toàn bộ lịch sử.
    public async Task<List<DeviceHistoryItem>> GetDeviceTelemetryHistoryAsync(string deviceCode)
    {
        var items = await api.GetForRoleAsync<List<DeviceHistoryItem>>($"api/Telemetry/device/{Uri.EscapeDataString(deviceCode)}");
        return items.OrderByDescending(item => item.Timestamp).Take(100).ToList();
    }

    // Irrigation
    public Task TriggerIrrigationAsync(int gardenId, string deviceId, int relayId, string action, int durationSec) =>
        api.SendForRoleAsync(HttpMethod.Post, "api/Irrigation/trigger", new { gardenId, deviceId, relayId, action, durationSec });

    // User Profile
    public Task<CurrentUser> GetCurrentUserAsync() => api.GetForRoleAsync<CurrentUser>("api/Auth/me");
    public Task InviteUserAsync(RegisterUserRequest request) => api.SendForRoleAsync(HttpMethod.Post, "api/Auth/register", request);
}
