using IGMS.MobileApp.Models;

namespace IGMS.MobileApp.Services;

public sealed class ManagementService(FarmerService api)
{
    public Task<List<GardenSummary>> GetGardensAsync() => api.GetForRoleAsync<List<GardenSummary>>("api/Gardens");
    public Task<List<ParcelSummary>> GetParcelsAsync() => api.GetForRoleAsync<List<ParcelSummary>>("api/Parcels");
    public Task<List<ManagedDevice>> GetDevicesAsync() => api.GetForRoleAsync<List<ManagedDevice>>("api/Devices");
    public Task<List<TelemetryReading>> GetLatestTelemetryAsync() => api.GetForRoleAsync<List<TelemetryReading>>("api/Telemetry/latest");
    public Task<CurrentUser> GetCurrentUserAsync() => api.GetForRoleAsync<CurrentUser>("api/Auth/me");
    public Task InviteUserAsync(RegisterUserRequest request) => api.SendForRoleAsync(HttpMethod.Post, "api/Auth/register", request);
}
