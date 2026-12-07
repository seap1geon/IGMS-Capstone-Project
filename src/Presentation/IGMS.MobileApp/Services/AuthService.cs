using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Net;
using IGMS.MobileApp.Models;

namespace IGMS.MobileApp.Services;

public sealed class AuthService(HttpClient httpClient, PushRegistrationService pushRegistrationService)
{
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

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
        await pushRegistrationService.RegisterCurrentDeviceAsync();
        return auth;
    }

    public Task<string?> GetAccessTokenAsync() =>
        SecureStorage.Default.GetAsync("access_token");

    public async Task<UserInfo?> RestoreSessionAsync(CancellationToken cancellationToken = default)
    {
        var refreshToken = await SecureStorage.Default.GetAsync("refresh_token");
        if (string.IsNullOrWhiteSpace(refreshToken)) return null;

        // Refresh first so startup succeeds even if the persisted access token expired while the app was closed.
        var accessToken = await RefreshAccessTokenAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(accessToken)) return null;

        using var request = new HttpRequestMessage(HttpMethod.Get, "api/Auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            ClearTokens();
            return null;
        }
        response.EnsureSuccessStatusCode();
        var user = await response.Content.ReadFromJsonAsync<UserInfo>(cancellationToken: cancellationToken);
        if (user is null || user.Roles.Count == 0)
        {
            ClearTokens();
            return null;
        }

        await pushRegistrationService.RegisterCurrentDeviceAsync(cancellationToken);
        return user;
    }

    public async Task<string?> RefreshAccessTokenAsync(CancellationToken cancellationToken = default)
    {
        var observedRefreshToken = await SecureStorage.Default.GetAsync("refresh_token");
        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            var accessToken = await SecureStorage.Default.GetAsync("access_token");
            var refreshToken = await SecureStorage.Default.GetAsync("refresh_token");
            if (string.IsNullOrWhiteSpace(accessToken) || string.IsNullOrWhiteSpace(refreshToken))
            {
                ClearTokens();
                return null;
            }

            // Another caller may have completed a rotation while this call waited for the lock.
            // Reuse its current access token instead of submitting the now-revoked refresh token.
            if (!string.Equals(observedRefreshToken, refreshToken, StringComparison.Ordinal))
                return accessToken;

            using var response = await httpClient.PostAsJsonAsync(
                "api/Auth/refresh-token",
                new { AccessToken = accessToken, RefreshToken = refreshToken },
                cancellationToken);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                var unauthorizedCurrentRefreshToken = await SecureStorage.Default.GetAsync("refresh_token");
                if (string.Equals(unauthorizedCurrentRefreshToken, refreshToken, StringComparison.Ordinal))
                    ClearTokens();
                return string.Equals(unauthorizedCurrentRefreshToken, refreshToken, StringComparison.Ordinal)
                    ? null
                    : await SecureStorage.Default.GetAsync("access_token");
            }
            response.EnsureSuccessStatusCode();
            var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(cancellationToken: cancellationToken);
            if (auth is null || string.IsNullOrWhiteSpace(auth.AccessToken) || string.IsNullOrWhiteSpace(auth.RefreshToken))
                throw new InvalidOperationException("Phản hồi làm mới phiên đăng nhập không hợp lệ.");

            // A refresh can finish after sign-out or a newer login. Do not restore or overwrite
            // credentials belonging to a different local session.
            var currentRefreshToken = await SecureStorage.Default.GetAsync("refresh_token");
            if (!string.Equals(currentRefreshToken, refreshToken, StringComparison.Ordinal))
                return await SecureStorage.Default.GetAsync("access_token");

            await SecureStorage.Default.SetAsync("access_token", auth.AccessToken);
            await SecureStorage.Default.SetAsync("refresh_token", auth.RefreshToken);
            return auth.AccessToken;
        }
        finally { _refreshLock.Release(); }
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

        // End the local session before making best-effort server cleanup calls. A slow or
        // unavailable API must never leave the signed-in workspace visible.
        ClearTokens();
        _ = RevokeRemoteSessionAsync(accessToken, refreshToken);
    }

    private async Task RevokeRemoteSessionAsync(string? accessToken, string? refreshToken)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            if (!string.IsNullOrWhiteSpace(accessToken))
                await pushRegistrationService.UnregisterCurrentDeviceAsync(accessToken, timeout.Token);

            if (!string.IsNullOrWhiteSpace(accessToken) && !string.IsNullOrWhiteSpace(refreshToken))
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "api/Auth/logout")
                {
                    Content = JsonContent.Create(new { RefreshToken = refreshToken })
                };
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                using var response = await httpClient.SendAsync(request, timeout.Token);
            }
        }
        catch (Exception)
        {
            // Server revocation is best effort; local credentials were already removed.
        }
    }
}
