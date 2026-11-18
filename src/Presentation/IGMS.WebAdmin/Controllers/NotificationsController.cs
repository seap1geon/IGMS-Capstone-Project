using System.Net.Http.Headers;
using System.Security.Claims;
using IGMS.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IGMS.WebAdmin.Controllers;

[Authorize(Roles = "SystemAdmin,FarmManager,Farmer")]
[Route("Notifications/[action]")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class NotificationsController(IHttpClientFactory clients, IGMSDbContext db) : Controller
{
    [HttpGet]
    public IActionResult RealtimeToken()
        => User.FindFirstValue("access_token") is { Length: > 0 } token
            ? Json(new { accessToken = token })
            : Unauthorized();

    [HttpGet]
    public Task<IActionResult> List(int page = 1, bool unreadOnly = false, CancellationToken ct = default)
        => ForwardAsync(HttpMethod.Get, $"api/notifications?page={page}&pageSize=15&unreadOnly={unreadOnly}", ct);

    [HttpGet]
    public Task<IActionResult> New(long afterId, long throughId, CancellationToken ct)
        => ForwardAsync(HttpMethod.Get,
            $"api/notifications?unreadOnly=true&pageSize=1&afterId={afterId}&throughId={throughId}", ct);

    [HttpGet]
    public Task<IActionResult> Critical(long? afterId, CancellationToken ct)
        => ForwardAsync(HttpMethod.Get,
            $"api/notifications?criticalUnread=true&pageSize=1&afterId={afterId}", ct);

    [HttpGet]
    public Task<IActionResult> UnreadCount(CancellationToken ct)
        => ForwardAsync(HttpMethod.Get, "api/notifications/unread-count", ct);

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> MarkRead(long id, CancellationToken ct)
        => ForwardAsync(HttpMethod.Post, $"api/notifications/{id}/read", ct);

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> MarkAllRead(CancellationToken ct)
        => ForwardAsync(HttpMethod.Post, "api/notifications/read-all", ct);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Acknowledge(long id, CancellationToken ct)
    {
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not { Length: > 0 } userId) return Unauthorized();
        var alert = await db.NotificationsVisibleTo(userId).Where(n => n.AlertLogId == id)
            .Select(n => n.Alert).FirstOrDefaultAsync(ct);
        if (alert is null) return NotFound();
        if (!alert.IsAcknowledged)
        {
            alert.IsAcknowledged = true;
            alert.AcknowledgedAt = DateTime.UtcNow;
            alert.AcknowledgedByUserId = userId;
            await db.SaveChangesAsync(ct);
        }
        return NoContent();
    }

    private async Task<IActionResult> ForwardAsync(HttpMethod method, string path, CancellationToken ct)
    {
        var token = User.FindFirstValue("access_token");
        if (string.IsNullOrWhiteSpace(token)) return Unauthorized();

        try
        {
            using var client = clients.CreateClient("IGMS.WebApi");
            using var request = new HttpRequestMessage(method, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode || response.StatusCode == System.Net.HttpStatusCode.NoContent)
                return StatusCode((int)response.StatusCode);

            return Content(await response.Content.ReadAsStringAsync(ct), "application/json");
        }
        catch (HttpRequestException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }
}
