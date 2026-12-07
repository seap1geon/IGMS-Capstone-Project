using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;

namespace IGMS.WebAdmin.Services;

/// <summary>
/// Gửi tín hiệu SignalR (ScopeChanged) qua IGMS.WebApi NotificationHub để trình duyệt
/// của Farmer / FarmManager bị ảnh hưởng tự đồng bộ dữ liệu tức thì mà không cần F5.
/// </summary>
public sealed class RealtimeScopeNotifier(
    IHttpClientFactory httpClientFactory,
    IHttpContextAccessor httpContextAccessor,
    ILogger<RealtimeScopeNotifier> logger)
{
    public Task NotifyUsersAsync(
        IEnumerable<string?> userIds,
        string reason,
        string message,
        bool forceLogout = false,
        CancellationToken ct = default)
    {
        var ids = userIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id!.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return ids.Count == 0
            ? Task.CompletedTask
            : SendAsync(ids, null, reason, message, forceLogout, ct);
    }

    public Task NotifyParcelsAsync(
        IEnumerable<int?> parcelIds,
        string reason,
        string message,
        CancellationToken ct = default)
    {
        var ids = parcelIds
            .Where(id => id.HasValue && id.Value > 0)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();
        return ids.Count == 0
            ? Task.CompletedTask
            : SendAsync(null, ids, reason, message, false, ct);
    }

    /// <summary>Đẩy tín hiệu SignalR NotificationsChanged (không reload trang) cho mọi người đang mở cảnh báo/bệnh hại của lô.</summary>
    public async Task NotifyParcelUpdatedAsync(int parcelId, CancellationToken ct = default)
    {
        if (parcelId <= 0) return;
        var token = httpContextAccessor.HttpContext?.User.FindFirstValue("access_token");
        if (string.IsNullOrWhiteSpace(token)) return;

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            using var client = httpClientFactory.CreateClient("IGMS.WebApi");
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/notifications/parcel-updated")
            {
                Content = JsonContent.Create(new { parcelId })
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await client.SendAsync(request, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogDebug("Parcel-updated broadcast returned HTTP {StatusCode} for parcel {ParcelId}",
                    (int)response.StatusCode, parcelId);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            logger.LogDebug(ex, "Skipped parcel-updated realtime broadcast for parcel {ParcelId}", parcelId);
        }
    }

    private async Task SendAsync(
        IReadOnlyList<string>? userIds,
        IReadOnlyList<int>? parcelIds,
        string reason,
        string message,
        bool forceLogout,
        CancellationToken ct)
    {
        var token = httpContextAccessor.HttpContext?.User.FindFirstValue("access_token");
        if (string.IsNullOrWhiteSpace(token)) return;

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            using var client = httpClientFactory.CreateClient("IGMS.WebApi");
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/notifications/scope-changed")
            {
                Content = JsonContent.Create(new
                {
                    userIds,
                    parcelIds,
                    reason,
                    message,
                    forceLogout
                })
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await client.SendAsync(request, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogDebug("Scope-changed broadcast returned HTTP {StatusCode} for reason {Reason}",
                    (int)response.StatusCode, reason);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            logger.LogDebug(ex, "Skipped scope-changed realtime broadcast ({Reason})", reason);
        }
    }
}
