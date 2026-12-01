using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Net;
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
            throw new InvalidOperationException("Email hoặc mật khẩu không đúng.");
        }

        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>()
            ?? throw new InvalidOperationException("Phản hồi đăng nhập từ máy chủ không hợp lệ.");

        await SecureStorage.Default.SetAsync("access_token", auth.AccessToken);
        await SecureStorage.Default.SetAsync("refresh_token", auth.RefreshToken);
        return auth;
    }

    public Task<string?> GetAccessTokenAsync() =>
        SecureStorage.Default.GetAsync("access_token");

    public async Task<string?> RefreshAccessTokenAsync()
    {
        var refreshToken = await SecureStorage.Default.GetAsync("refresh_token");
        if (string.IsNullOrWhiteSpace(refreshToken)) return null;

        using var response = await httpClient.PostAsJsonAsync("api/Auth/refresh-token", new { RefreshToken = refreshToken });
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            ClearTokens();
            return null;
        }
        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        if (auth is null || string.IsNullOrWhiteSpace(auth.AccessToken) || string.IsNullOrWhiteSpace(auth.RefreshToken))
            throw new InvalidOperationException("Phản hồi làm mới phiên đăng nhập không hợp lệ.");

        await SecureStorage.Default.SetAsync("access_token", auth.AccessToken);
        await SecureStorage.Default.SetAsync("refresh_token", auth.RefreshToken);
        return auth.AccessToken;
    }

    public void ClearTokens()
    {
        SecureStorage.Default.Remove("access_token");
        SecureStorage.Default.Remove("refresh_token");
    }

    public async Task LogoutAsync()
    {
        var accessToken = await SecureStorage.Default.GetAsync("access_token");
        var refreshToken = await SecureStorage.Default.GetAsync("refresh_token");

        try
        {
            if (!string.IsNullOrWhiteSpace(accessToken) && !string.IsNullOrWhiteSpace(refreshToken))
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "api/Auth/logout")
                {
                    Content = JsonContent.Create(new { RefreshToken = refreshToken })
                };
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                using var response = await httpClient.SendAsync(request);
            }
        }
        catch (HttpRequestException)
        {
            // The local session is still cleared if the API is unavailable.
        }
        catch (TaskCanceledException)
        {
            // A timed out logout request must not keep the user signed in locally.
        }
        finally
        {
            ClearTokens();
        }
    }
}
