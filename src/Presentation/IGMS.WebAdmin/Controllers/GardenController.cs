using System.Net.Http.Headers;
using System.Net.Http.Json;
using IGMS.Application.DTOs;
using IGMS.WebAdmin.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static IGMS.WebAdmin.Controllers.BackendErrors;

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
        catch (Exception ex) when (IsBackendFailure(ex))
        {
            _logger.LogError(ex, "Unable to load gardens from WebApi");
            TempData["ErrorMessage"] = "Chưa tải được danh sách vườn vì máy chủ dữ liệu chưa phản hồi. Vui lòng tải lại trang.";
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

        await SendMutationAsync(() => Api().PostAsJsonAsync("api/gardens", request), "Tạo vườn thành công.", "Không thể tạo vườn.");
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

        await SendMutationAsync(() => Api().PutAsJsonAsync($"api/gardens/{id}", request), "Đã cập nhật vườn.", "Không thể cập nhật vườn.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        await SendMutationAsync(() => Api().DeleteAsync($"api/gardens/{id}"), "Đã xóa vườn và các lô/thiết bị trực thuộc.", "Không thể xóa vườn.");
        return RedirectToAction(nameof(Index));
    }

    private HttpClient Api()
    {
        var client = _httpClientFactory.CreateClient("IGMS.WebApi");
        var token = User.FindFirst("access_token")?.Value;
        if (!string.IsNullOrWhiteSpace(token)) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private async Task SendMutationAsync(Func<Task<HttpResponseMessage>> send, string success, string failure)
    {
        try
        {
            using var response = await send();
            if (response.IsSuccessStatusCode)
            {
                // The API commits the audit record together with the garden mutation.
                TempData["SuccessMessage"] = success;
                return;
            }

            var apiMessage = await ReadApiMessageAsync(response);
            TempData["ErrorMessage"] = response.StatusCode switch
            {
                System.Net.HttpStatusCode.Unauthorized => "Phiên đăng nhập hết hạn. Hãy đăng nhập lại.",
                System.Net.HttpStatusCode.Forbidden => "Bạn không có quyền quản lý vườn này.",
                System.Net.HttpStatusCode.NotFound => "Không tìm thấy vườn.",
                _ => apiMessage ?? failure
            };
        }
        catch (Exception ex) when (IsBackendFailure(ex))
        {
            _logger.LogError(ex, "Garden mutation failed because WebApi is unavailable");
            TempData["ErrorMessage"] = "Máy chủ dữ liệu chưa phản hồi. Vui lòng thử lại sau ít phút.";
        }
    }

    private static async Task<string?> ReadApiMessageAsync(HttpResponseMessage response)
    {
        try
        {
            var error = await response.Content.ReadFromJsonAsync<ApiErrorDto>();
            return string.IsNullOrWhiteSpace(error?.Message) ? null : error.Message;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private sealed class ApiErrorDto
    {
        public string? Message { get; init; }
    }
}
