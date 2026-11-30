using System.Net.Http.Headers;
using System.Net.Http.Json;
using IGMS.MobileApp.Models;

namespace IGMS.MobileApp.Services;

public sealed class TelemetryService(HttpClient httpClient, AuthService authService)
{
    public async Task<IReadOnlyList<TelemetryReading>> GetLatestAsync()
    {
        var accessToken = await authService.GetAccessTokenAsync();
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            throw new InvalidOperationException("Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, "api/Telemetry/latest");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await httpClient.SendAsync(request);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshedToken = await authService.RefreshAccessTokenAsync();
            if (!string.IsNullOrWhiteSpace(refreshedToken))
            {
                using var retry = new HttpRequestMessage(HttpMethod.Get, "api/Telemetry/latest");
                retry.Headers.Authorization = new AuthenticationHeaderValue("Bearer", refreshedToken);
                using var retryResponse = await httpClient.SendAsync(retry);
                retryResponse.EnsureSuccessStatusCode();
                return await retryResponse.Content.ReadFromJsonAsync<List<TelemetryReading>>() ?? [];
            }
        }
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<List<TelemetryReading>>() ?? [];
    }
}
