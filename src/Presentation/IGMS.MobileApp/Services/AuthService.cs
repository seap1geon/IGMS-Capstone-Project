using System.Net.Http.Json;
using IGMS.MobileApp.Models;

namespace IGMS.MobileApp.Services;

public sealed class AuthService(HttpClient httpClient)
{
    public async Task<AuthResponse> LoginAsync(string email, string password)
    {
        using var response = await httpClient.PostAsJsonAsync(
            "api/Auth/login",
            new LoginRequest { Email = email, Password = password });

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException("Email or password is incorrect.");
        }

        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>()
            ?? throw new InvalidOperationException("The API returned an invalid login response.");

        await SecureStorage.Default.SetAsync("access_token", auth.AccessToken);
        await SecureStorage.Default.SetAsync("refresh_token", auth.RefreshToken);
        return auth;
    }

    public Task<string?> GetAccessTokenAsync() =>
        SecureStorage.Default.GetAsync("access_token");
}
