using System.Net.Http.Headers;
using System.Net.Http.Json;
using IGMS.MobileApp.Models;

namespace IGMS.MobileApp.Services;

public sealed class FarmerService(HttpClient httpClient, AuthService authService)
{
    public Task<FarmerDashboard> GetDashboardAsync() => GetAsync<FarmerDashboard>("api/farmer/dashboard");
    public async Task<IReadOnlyList<FarmerAlert>> GetAlertsAsync()
        => (await GetAsync<PagedResult<FarmerAlert>>("api/farmer/alerts?acknowledged=false")).Items;
    public Task<FarmerReportSummary> GetReportSummaryAsync() => GetAsync<FarmerReportSummary>("api/farmer/reports/summary");
    public async Task<IReadOnlyList<FarmerJournal>> GetJournalsAsync() => await GetAsync<List<FarmerJournal>>("api/farmer/journals");

    public Task AcknowledgeAlertAsync(long id) => SendAsync(HttpMethod.Post, $"api/farmer/alerts/{id}/acknowledge");
    public Task SendIrrigationCommandAsync(IrrigationRequest request) => SendAsync(HttpMethod.Post, "api/farmer/irrigation", request);
    public Task CreateJournalAsync(JournalRequest request) => SendAsync(HttpMethod.Post, "api/farmer/journals", request);
    public Task UpdateJournalAsync(long id, JournalRequest request) => SendAsync(HttpMethod.Put, $"api/farmer/journals/{id}", request);
    public Task DeleteJournalAsync(long id) => SendAsync(HttpMethod.Delete, $"api/farmer/journals/{id}");
    public Task<T> GetForRoleAsync<T>(string path) => GetAsync<T>(path);
    public Task SendForRoleAsync(HttpMethod method, string path, object? body = null) => SendAsync(method, path, body);

    private async Task<T> GetAsync<T>(string path)
    {
        using var request = await CreateRequestAsync(HttpMethod.Get, path);
        using var response = await httpClient.SendAsync(request);
        await EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<T>() ?? throw new InvalidOperationException("The API returned no data.");
    }

    private async Task SendAsync(HttpMethod method, string path, object? body = null)
    {
        using var request = await CreateRequestAsync(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await httpClient.SendAsync(request);
        await EnsureSuccessAsync(response);
    }

    private async Task<HttpRequestMessage> CreateRequestAsync(HttpMethod method, string path)
    {
        var token = await authService.GetAccessTokenAsync();
        if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("Your session has expired. Sign in again.");
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;
        var message = await response.Content.ReadAsStringAsync();
        throw new InvalidOperationException(string.IsNullOrWhiteSpace(message) ? "The requested operation could not be completed." : message);
    }
}
