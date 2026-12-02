using System.Net.Http.Headers;
using System.Security.Claims;
using IGMS.Application.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IGMS.WebAdmin.Controllers;

[Authorize(Roles = "Farmer,FarmManager")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FarmAssistantController(IHttpClientFactory clients) : Controller
{
    [HttpGet]
    public Task<IActionResult> Parcels(CancellationToken ct) =>
        ForwardAsync(HttpMethod.Get, "api/farm-assistant/parcels", null, ct);

    [HttpGet]
    public Task<IActionResult> Alerts(int parcelId, long? alertId, CancellationToken ct) =>
        ForwardAsync(HttpMethod.Get, $"api/farm-assistant/parcels/{parcelId}/alerts?alertId={alertId}", null, ct);

    [HttpGet]
    public Task<IActionResult> Chart(int parcelId, string metric, DateTimeOffset from, DateTimeOffset to,
        long? alertId, CancellationToken ct) =>
        ForwardAsync(HttpMethod.Get, $"api/farm-assistant/parcels/{parcelId}/chart?" +
            $"metric={Uri.EscapeDataString(metric ?? "")}&from={Uri.EscapeDataString(from.ToString("O"))}" +
            $"&to={Uri.EscapeDataString(to.ToString("O"))}&alertId={alertId}", null, ct);

    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(4096)]
    public Task<IActionResult> Ask([FromBody] FarmAssistantQuestion? question, CancellationToken ct) =>
        question is null || !ModelState.IsValid ? Task.FromResult<IActionResult>(BadRequest()) :
            ForwardAsync(HttpMethod.Post, "api/farm-assistant/ask", question, ct);

    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(24576)]
    public Task<IActionResult> Chat([FromBody] FarmAssistantQuestion? question, CancellationToken ct) =>
        question is null || !ModelState.IsValid ? Task.FromResult<IActionResult>(BadRequest()) :
            ForwardAsync(HttpMethod.Post, "api/farm-assistant/chat", question, ct);

    private async Task<IActionResult> ForwardAsync(HttpMethod method, string path, FarmAssistantQuestion? question, CancellationToken ct)
    {
        var token = User.FindFirstValue("access_token");
        if (string.IsNullOrWhiteSpace(token)) return Unauthorized();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        // Give WebAPI time to return its own Gemini timeout response (up to 18 seconds).
        deadline.CancelAfter(TimeSpan.FromSeconds(question is not null ? 25 : 15));
        try
        {
            using var client = clients.CreateClient("IGMS.WebApi");
            using var request = new HttpRequestMessage(method, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (question is not null) request.Content = JsonContent.Create(question);
            using var response = await client.SendAsync(request, deadline.Token);
            return new ContentResult
            {
                StatusCode = (int)response.StatusCode,
                ContentType = "application/json",
                Content = await response.Content.ReadAsStringAsync(deadline.Token)
            };
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or OperationCanceledException)
        {
            return StatusCode(503, new { message = "Trợ lý tạm thời chưa truy cập được WebAPI." });
        }
    }
}
