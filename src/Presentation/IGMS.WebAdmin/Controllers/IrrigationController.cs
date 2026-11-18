using System.Net.Http.Headers;
using System.Security.Claims;
using IGMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IGMS.WebAdmin.Controllers;

[Authorize(Roles = "SystemAdmin,FarmManager,Farmer")]
public sealed class IrrigationController(IHttpClientFactory clients) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        try
        {
            var targets = await Api().GetFromJsonAsync<IrrigationTargets>("api/irrigation/targets", ct);
            return View(targets ?? new(false, 120, []));
        }
        catch (HttpRequestException)
        {
            ViewBag.ConnectionError = "Không tải được thiết bị. Kiểm tra kết nối hoặc đăng nhập lại.";
            return View(new IrrigationTargets(false, 120, []));
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Send([FromBody] IrrigationRequest input, CancellationToken ct)
    {
        var farmerOnly = User.IsInRole("Farmer") && !User.IsInRole("SystemAdmin") && !User.IsInRole("FarmManager");
        return ForwardAsync(HttpMethod.Post, farmerOnly ? "api/farmer/irrigation" : "api/irrigation/trigger", ct, input);
    }

    [HttpGet]
    public Task<IActionResult> Command(string commandId, CancellationToken ct) =>
        ForwardAsync(HttpMethod.Get, "api/irrigation/commands/" + Uri.EscapeDataString(commandId), ct);

    private HttpClient Api()
    {
        var client = clients.CreateClient("IGMS.WebApi");
        var token = User.FindFirstValue("access_token");
        if (!string.IsNullOrEmpty(token)) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private async Task<IActionResult> ForwardAsync(HttpMethod method, string path, CancellationToken ct, object? body = null)
    {
        try
        {
            using var request = new HttpRequestMessage(method, path);
            if (body is not null) request.Content = JsonContent.Create(body);
            if (Request.Headers.TryGetValue("Idempotency-Key", out var key)) request.Headers.TryAddWithoutValidation("Idempotency-Key", key.ToArray());
            using var response = await Api().SendAsync(request, ct);
            return new ContentResult { StatusCode = (int)response.StatusCode, ContentType = "application/json", Content = await response.Content.ReadAsStringAsync(ct) };
        }
        catch (HttpRequestException)
        {
            return StatusCode(503, new { message = "Không xác định được kết quả kết nối API. Không tự gửi lại lệnh; hãy kiểm tra trạng thái." });
        }
    }
}
