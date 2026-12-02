using System.Net.Http.Headers;
using System.Net.Http.Json;
using IGMS.Application.DTOs;
using IGMS.WebAdmin.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static IGMS.WebAdmin.Controllers.BackendErrors;

namespace IGMS.WebAdmin.Controllers;

[Authorize(Roles = "FarmManager")]
public class ParcelController : Controller
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<ParcelController> _logger;

    public ParcelController(IHttpClientFactory httpClientFactory, ILogger<ParcelController> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int? gardenId)
    {
        try
        {
            var api = Api();
            var parcels = await api.GetFromJsonAsync<List<ParcelResponseDto>>("api/parcels") ?? new();
            var gardens = await api.GetFromJsonAsync<List<GardenSummaryDto>>("api/gardens/assigned") ?? new();
            var devices = await api.GetFromJsonAsync<List<ParcelDeviceDto>>("api/devices") ?? new();
            if (gardenId.HasValue && gardens.All(g => g.Id != gardenId.Value)) return NotFound();

            var selectedGarden = gardens.FirstOrDefault(g => g.Id == gardenId);
            return View(new ParcelPageViewModel
            {
                Parcels = gardenId.HasValue ? parcels.Where(p => p.GardenId == gardenId.Value).ToList() : parcels,
                Gardens = gardens,
                Devices = devices,
                SelectedGardenId = gardenId,
                SelectedGardenName = selectedGarden?.Name
            });
        }
        catch (Exception ex) when (IsBackendFailure(ex))
        {
            _logger.LogError(ex, "Unable to load parcels from WebApi");
            TempData["ErrorMessage"] = "Chưa tải được danh sách lô vì máy chủ dữ liệu chưa phản hồi. Vui lòng tải lại trang sau ít phút.";
            return View(new ParcelPageViewModel { SelectedGardenId = gardenId });
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ParcelUpsertDto request)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = "Thông tin lô chưa hợp lệ. Hãy nhập tên lô, vườn trực thuộc và ngưỡng tưới từ 0 đến 100.";
            return RedirectToAction(nameof(Index), new { gardenId = request.GardenId });
        }

        await SendMutationAsync(() => Api().PostAsJsonAsync("api/parcels", request), "Đã tạo lô canh tác.", "Không thể tạo lô.");
        return RedirectToAction(nameof(Index), new { gardenId = request.GardenId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, ParcelUpsertDto request)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = "Thông tin lô chưa hợp lệ.";
            return RedirectToAction(nameof(Index), new { gardenId = request.GardenId });
        }

        await SendMutationAsync(() => Api().PutAsJsonAsync($"api/parcels/{id}", request), "Đã cập nhật lô canh tác.", "Không thể cập nhật lô.");
        return RedirectToAction(nameof(Index), new { gardenId = request.GardenId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, int gardenId)
    {
        await SendMutationAsync(() => Api().DeleteAsync($"api/parcels/{id}"), "Đã xóa lô canh tác.", "Không thể xóa lô.");
        return RedirectToAction(nameof(Index), new { gardenId });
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
                TempData["SuccessMessage"] = success;
                return;
            }

            var apiError = response.StatusCode is System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.Conflict or System.Net.HttpStatusCode.UnprocessableEntity
                ? await response.Content.ReadFromJsonAsync<ApiErrorDto>()
                : null;
            TempData["ErrorMessage"] = apiError?.Message ?? response.StatusCode switch
            {
                System.Net.HttpStatusCode.Unauthorized => "Phiên đăng nhập hết hạn. Hãy đăng nhập lại.",
                System.Net.HttpStatusCode.Forbidden => "Bạn không được phân công quản lý vườn đã chọn.",
                System.Net.HttpStatusCode.NotFound => "Không tìm thấy lô canh tác.",
                _ => failure
            };
        }
        catch (Exception ex) when (IsBackendFailure(ex))
        {
            _logger.LogError(ex, "Parcel mutation failed because WebApi is unavailable");
            TempData["ErrorMessage"] = "Máy chủ dữ liệu chưa phản hồi. Vui lòng thử lại sau ít phút.";
        }
    }

    private sealed class ApiErrorDto
    {
        public string? Message { get; set; }
    }
}
