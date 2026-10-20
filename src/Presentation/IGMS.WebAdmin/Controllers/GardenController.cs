using System.Net.Http.Headers;
using System.Net.Http.Json;
using IGMS.Application.DTOs;
using IGMS.WebAdmin.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IGMS.WebAdmin.Controllers;

[Authorize(Roles = "SystemAdmin,FarmManager")]
public class GardenController : Controller
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<GardenController> _logger;

    public GardenController(IHttpClientFactory httpClientFactory, ILogger<GardenController> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        try
        {
            var gardens = await Api().GetFromJsonAsync<List<GardenResponseDto>>("api/gardens") ?? new();
            return View(new GardenPageViewModel { Gardens = gardens });
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Unable to load gardens from WebApi");
            TempData["ErrorMessage"] = "Không tải được danh sách vườn từ WebApi.";
            return View(new GardenPageViewModel());
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(GardenUpsertDto request)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = "Thông tin vườn chưa hợp lệ. Vui lòng kiểm tra tên, vị trí và các lô ban đầu.";
            return RedirectToAction(nameof(Index));
        }

        await SendMutationAsync(() => Api().PostAsJsonAsync("api/gardens", request), "Tạo vườn thành công.", "Không thể tạo vườn.", "CREATE", $"Vườn: {request.Name}");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, GardenUpsertDto request)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = "Thông tin vườn chưa hợp lệ.";
            return RedirectToAction(nameof(Index));
        }

        await SendMutationAsync(() => Api().PutAsJsonAsync($"api/gardens/{id}", request), "Đã cập nhật vườn.", "Không thể cập nhật vườn.", "UPDATE", $"Vườn #{id}: {request.Name}");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        await SendMutationAsync(() => Api().DeleteAsync($"api/gardens/{id}"), "Đã xóa vườn và các lô/thiết bị trực thuộc.", "Không thể xóa vườn.", "DELETE", $"Vườn #{id}");
        return RedirectToAction(nameof(Index));
    }

    private HttpClient Api()
    {
        var client = _httpClientFactory.CreateClient("IGMS.WebApi");
        var token = User.FindFirst("access_token")?.Value;
        if (!string.IsNullOrWhiteSpace(token)) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private async Task SendMutationAsync(Func<Task<HttpResponseMessage>> send, string success, string failure, string auditAction, string target)
    {
        try
        {
            using var response = await send();
            if (response.IsSuccessStatusCode)
            {
                await HttpContext.RecordAuditAsync(auditAction, User.Identity?.Name ?? "Unknown", $"{target}. {success}");
                TempData["SuccessMessage"] = success;
                return;
            }

            TempData["ErrorMessage"] = response.StatusCode switch
            {
                System.Net.HttpStatusCode.Unauthorized => "Phiên đăng nhập hết hạn. Hãy đăng nhập lại.",
                System.Net.HttpStatusCode.Forbidden => "Bạn không có quyền quản lý vườn này.",
                System.Net.HttpStatusCode.NotFound => "Không tìm thấy vườn.",
                _ => failure
            };
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Garden mutation failed because WebApi is unavailable");
            TempData["ErrorMessage"] = "Không kết nối được WebApi.";
        }
    }
}
