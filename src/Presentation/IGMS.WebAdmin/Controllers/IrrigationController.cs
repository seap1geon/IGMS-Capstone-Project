using System.Net.Http.Headers;
using System.Security.Claims;
using IGMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IGMS.WebAdmin.Controllers;

[Authorize(Roles = "SystemAdmin,FarmManager,Farmer")]
public sealed class IrrigationController(IHttpClientFactory clients, IServiceProvider services) : Controller
{
    private IGMS.Persistence.IGMSDbContext? Db => services.GetService<IGMS.Persistence.IGMSDbContext>();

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
    public async Task<IActionResult> Send([FromBody] IrrigationRequest input, [FromQuery] bool confirmHold = false, CancellationToken ct = default)
    {
        var farmerOnly = User.IsInRole("Farmer") && !User.IsInRole("SystemAdmin") && !User.IsInRole("FarmManager");
        if (!farmerOnly && input.Action == "ON" && Db != null)
        {
            // Lô đang tạm dừng tưới để phòng bệnh: quản lý phải xác nhận mới gửi lệnh tưới tay, và lần đó được ghi lại.
            var hold = await Db.IrrigationHolds
                .Where(item => item.EndedAt == null && item.Device.DeviceCode == input.DeviceId
                    && (input.GardenId == null || item.GardenId == input.GardenId))
                .OrderBy(item => item.StartedAt)
                .FirstOrDefaultAsync(ct);
            if (hold != null)
            {
                if (!confirmHold)
                    return Conflict(new
                    {
                        message = $"Lô đang tạm dừng tưới ({IGMS.Domain.Ginseng.IrrigationGuardTypes.Label(hold.GuardType)}): {hold.Reason}. Hãy xác nhận nếu vẫn muốn tưới.",
                        requiresHoldConfirmation = true
                    });
                hold.ManualOverrideCount++;
                hold.LastManualOverrideAt = DateTime.UtcNow;
                hold.LastManualOverrideBy = User.FindFirstValue(ClaimTypes.NameIdentifier);
                await Db.SaveChangesAsync(ct);
            }
        }
        return await ForwardAsync(HttpMethod.Post, farmerOnly ? "api/farmer/irrigation" : "api/irrigation/trigger", ct, input);
    }

    [HttpGet]
    public Task<IActionResult> Command(string commandId, CancellationToken ct) =>
        ForwardAsync(HttpMethod.Get, "api/irrigation/commands/" + Uri.EscapeDataString(commandId), ct);

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> UpdateLightThreshold([FromBody] LightThresholdRequest input, CancellationToken ct) =>
        ForwardAsync(HttpMethod.Post, "api/irrigation/light-threshold", ct, input);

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
            return StatusCode(503, new { message = "Chưa rõ lệnh đã tới thiết bị hay chưa vì máy chủ dữ liệu không phản hồi. Hệ thống không tự gửi lại; hãy kiểm tra trạng thái thiết bị trước khi bấm lại." });
        }
    }
}
