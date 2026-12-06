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
    public Task CreateAdminDeviceAsync(DeviceMutationRequest request) => api.SendForRoleAsync(HttpMethod.Post, "api/Devices", request);
    public Task UpdateAdminDeviceAsync(int id, DeviceMutationRequest request) => api.SendForRoleAsync(HttpMethod.Put, $"api/Devices/{id}", request);
    public Task DeleteDeviceAsync(int id) => api.SendForRoleAsync(HttpMethod.Delete, $"api/Devices/{id}");

    // Telemetry & Device history
    // api/Telemetry/latest trả tên trường snake_case (device_id, soil_moisture...), nên đọc qua LatestTelemetryWire.
    public async Task<List<TelemetryReading>> GetLatestTelemetryAsync() =>
        (await api.GetForRoleAsync<List<LatestTelemetryWire>>("api/Telemetry/latest")).Select(item => item.ToReading()).ToList();

    public async Task RefreshDeviceConnectivityAsync(IEnumerable<ManagedDevice> devices)
    {
        var targets = devices.ToList();
        if (targets.Count == 0) return;

        var latestByDevice = (await GetLatestTelemetryAsync())
            .GroupBy(reading => reading.DeviceId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.MaxBy(reading => reading.Timestamp)!.Timestamp,
                StringComparer.OrdinalIgnoreCase);

        foreach (var device in targets)
            device.LastTelemetryUtc = latestByDevice.GetValueOrDefault(device.DeviceCode);
    }

    // Hiển thị 20 mốc gần nhất để màn hình chi tiết thiết bị luôn gọn và dễ cập nhật.
    public async Task<List<DeviceHistoryItem>> GetDeviceTelemetryHistoryAsync(string deviceCode)
    {
        var items = await api.GetForRoleAsync<List<DeviceHistoryItem>>($"api/Telemetry/device/{Uri.EscapeDataString(deviceCode)}?take=20");
        return items.OrderByDescending(item => item.Timestamp).Take(20).ToList();
    }

    // Irrigation
    public Task TriggerIrrigationAsync(int gardenId, string deviceId, int relayId, string action, int durationSec) =>
        api.SendForRoleAsync(HttpMethod.Post, "api/Irrigation/trigger", new { gardenId, deviceId, relayId, action, durationSec });

    // User Profile
    public Task<CurrentUser> GetCurrentUserAsync() => api.GetForRoleAsync<CurrentUser>("api/Auth/me");
    public Task<InvitationResponse> InviteUserAsync(RegisterUserRequest request) => api.SendAndReadForRoleAsync<InvitationResponse>(HttpMethod.Post, "api/Auth/register", request);
    public Task<InvitationResponse> ResendInvitationAsync(string userId) =>
        api.SendAndReadForRoleAsync<InvitationResponse>(HttpMethod.Post, $"api/Auth/invitations/{Uri.EscapeDataString(userId)}/resend");

    // SystemAdmin garden staffing (all routes are backed by IGardenStaffService in WebAPI).
    public Task<List<GardenStaffSummary>> GetGardenStaffOverviewAsync() =>
        api.GetForRoleAsync<List<GardenStaffSummary>>("api/gardens/staff");

    public Task<GardenStaffDetail> GetGardenStaffAsync(int gardenId) =>
        api.GetForRoleAsync<GardenStaffDetail>($"api/gardens/{gardenId}/staff");

    public Task<List<StaffCandidate>> GetFarmerCandidatesAsync(int gardenId, string? search = null) =>
        api.GetForRoleAsync<List<StaffCandidate>>(BuildCandidatePath($"api/gardens/{gardenId}/staff/farmer-candidates", search));

    public Task<List<StaffCandidate>> GetManagerCandidatesAsync(int gardenId, string? search = null) =>
        api.GetForRoleAsync<List<StaffCandidate>>(BuildCandidatePath($"api/gardens/{gardenId}/staff/manager-candidates", search));

    public Task<StaffActionResponse> AddFarmerToGardenAsync(int gardenId, string userId) =>
        api.SendAndReadForRoleAsync<StaffActionResponse>(HttpMethod.Post, $"api/gardens/{gardenId}/farmers", new StaffMemberRequest { UserId = userId });

    public Task<StaffActionResponse> RemoveFarmerFromGardenAsync(int gardenId, string userId) =>
        api.SendAndReadForRoleAsync<StaffActionResponse>(HttpMethod.Delete, $"api/gardens/{gardenId}/farmers/{Uri.EscapeDataString(userId)}");

    public Task<StaffActionResponse> InviteFarmerToGardenAsync(int gardenId, InviteFarmerRequest request) =>
        api.SendAndReadForRoleAsync<StaffActionResponse>(HttpMethod.Post, $"api/gardens/{gardenId}/farmers/invite", request);

    public Task<StaffActionResponse> AddManagerToGardenAsync(int gardenId, string userId) =>
        api.SendAndReadForRoleAsync<StaffActionResponse>(HttpMethod.Post, $"api/gardens/{gardenId}/managers", new StaffMemberRequest { UserId = userId });

    public Task<StaffActionResponse> RemoveManagerFromGardenAsync(int gardenId, string userId) =>
        api.SendAndReadForRoleAsync<StaffActionResponse>(HttpMethod.Delete, $"api/gardens/{gardenId}/managers/{Uri.EscapeDataString(userId)}");

    private static string BuildCandidatePath(string endpoint, string? search) =>
        string.IsNullOrWhiteSpace(search) ? endpoint : $"{endpoint}?search={Uri.EscapeDataString(search.Trim())}";
}
