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
            throw new InvalidOperationException("Your session has expired. Sign in again.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, "api/Telemetry/latest");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await httpClient.SendAsync(request);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<List<TelemetryReading>>() ?? [];
    }
}
