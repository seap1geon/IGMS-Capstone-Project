using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using IGMS.MobileApp.Models;

namespace IGMS.MobileApp.Services;

public sealed class FarmerService(HttpClient httpClient, AuthService authService)
{
    public async Task<FarmerContext> GetContextAsync()
    {
        try
        {
            return await GetAsync<FarmerContext>("api/farmer/context");
        }
        catch (InvalidOperationException exception) when (
            string.Equals(exception.Message, "Bạn không có quyền thực hiện thao tác này.", StringComparison.Ordinal))
        {
            // Older API deployments return 403 when a farmer has no garden.
            return new FarmerContext { HasAssignedParcels = false };
        }
    }
    public Task<FarmerDashboard> GetDashboardAsync() => GetAsync<FarmerDashboard>("api/farmer/dashboard");
    public Task<FarmerDiseaseBoard> GetDiseasesAsync(int? parcelId = null, string? status = null)
    {
        var query = new List<string>();
        if (parcelId.HasValue) query.Add($"parcelId={parcelId.Value}");
        if (!string.IsNullOrWhiteSpace(status)) query.Add($"status={Uri.EscapeDataString(status)}");
        var path = query.Count == 0 ? "api/farmer/diseases" : $"api/farmer/diseases?{string.Join("&", query)}";
        return GetAsync<FarmerDiseaseBoard>(path);
    }
    public Task<FarmerDiseaseActionResponse> CreateParcelDiseaseAsync(int parcelId, CreateFarmerDiseaseRequest request) =>
        SendAndReadAsync<FarmerDiseaseActionResponse>(HttpMethod.Post, $"api/farmer/parcels/{parcelId}/diseases", request);
    public Task<FarmerDiseaseActionResponse> ResolveParcelDiseaseAsync(int parcelId, long id, ResolveFarmerDiseaseRequest request) =>
        SendAndReadAsync<FarmerDiseaseActionResponse>(HttpMethod.Post, $"api/farmer/parcels/{parcelId}/diseases/{id}/resolve", request);
    public async Task<IReadOnlyList<FarmerAlert>> GetAlertsAsync(bool? acknowledged = null, int pageSize = 50)
    {
        var alerts = new List<FarmerAlert>();
        var page = 1;
        int total;
        do
        {
            var result = await GetAlertsPageAsync(acknowledged, page++, pageSize);
            alerts.AddRange(result.Items);
            total = result.TotalCount;
        } while (alerts.Count < total);
        return alerts;
    }
    public async Task<PagedResult<FarmerAlert>> GetAlertsPageAsync(bool? acknowledged, int page, int pageSize)
    {
        var status = acknowledged.HasValue ? $"&acknowledged={acknowledged.Value.ToString().ToLowerInvariant()}" : string.Empty;
        return await GetAsync<PagedResult<FarmerAlert>>($"api/farmer/alerts?page={Math.Max(1, page)}&pageSize={Math.Clamp(pageSize, 1, 50)}{status}");
    }
    public Task<FarmerReportSummary> GetReportSummaryAsync(DateTime? from = null, DateTime? to = null, int? parcelId = null, string? deviceId = null)
        => GetAsync<FarmerReportSummary>(BuildReportQuery("api/farmer/reports/summary", from, to, parcelId, deviceId));
    public Task<List<FarmerEnvironmentPoint>> GetEnvironmentReportAsync(DateTime from, DateTime to, int? parcelId = null, string? deviceId = null)
        => GetAsync<List<FarmerEnvironmentPoint>>(BuildReportQuery("api/farmer/reports/environment", from, to, parcelId, deviceId));
    public async Task<IReadOnlyList<FarmerJournal>> GetJournalsAsync() => await GetAsync<List<FarmerJournal>>("api/farmer/journals");

    public Task AcknowledgeAlertAsync(long id, bool unresolve = false) => SendAsync(HttpMethod.Post, $"api/farmer/alerts/{id}/acknowledge?unresolve={unresolve.ToString().ToLowerInvariant()}");
    public Task SendIrrigationCommandAsync(IrrigationRequest request) => SendAsync(HttpMethod.Post, "api/farmer/irrigation", request);
    public Task UpdateLightThresholdAsync(string deviceCode, double low, double high, bool autoEnabled) =>
        SendAsync(HttpMethod.Post, "api/farmer/config/light-threshold",
            new { deviceId = deviceCode, lowThreshold = low, highThreshold = high, isAutoLightEnabled = autoEnabled });
    public Task CreateJournalAsync(JournalRequest request) => SendAsync(HttpMethod.Post, "api/farmer/journals", request);
    public Task UpdateJournalAsync(long id, JournalRequest request) => SendAsync(HttpMethod.Put, $"api/farmer/journals/{id}", request);
    public Task DeleteJournalAsync(long id) => SendAsync(HttpMethod.Delete, $"api/farmer/journals/{id}");
    public Task<T> GetForRoleAsync<T>(string path) => GetAsync<T>(path);
    public Task SendForRoleAsync(HttpMethod method, string path, object? body = null) => SendAsync(method, path, body);
    public Task<T> SendAndReadForRoleAsync<T>(HttpMethod method, string path, object? body = null) => SendAndReadAsync<T>(method, path, body);

    private static string BuildReportQuery(string endpoint, DateTime? from, DateTime? to, int? parcelId, string? deviceId)
    {
        var query = new List<string>();
        if (from.HasValue) query.Add($"from={Uri.EscapeDataString(from.Value.ToUniversalTime().ToString("O"))}");
        if (to.HasValue) query.Add($"to={Uri.EscapeDataString(to.Value.ToUniversalTime().ToString("O"))}");
        if (parcelId.HasValue) query.Add($"parcelId={parcelId.Value}");
        if (!string.IsNullOrWhiteSpace(deviceId)) query.Add($"deviceId={Uri.EscapeDataString(deviceId)}");
        return query.Count == 0 ? endpoint : $"{endpoint}?{string.Join("&", query)}";
    }

    private async Task<T> GetAsync<T>(string path)
    {
        using var request = await CreateRequestAsync(HttpMethod.Get, path);
        using var response = await httpClient.SendAsync(request);
        if (response.StatusCode == HttpStatusCode.Unauthorized && await RetryWithRefreshAsync(response))
        {
            using var retry = await CreateRequestAsync(HttpMethod.Get, path);
            using var retryResponse = await httpClient.SendAsync(retry);
            await EnsureSuccessAsync(retryResponse);
            return await retryResponse.Content.ReadFromJsonAsync<T>() ?? throw new InvalidOperationException("Máy chủ không phản hồi dữ liệu.");
        }
        await EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<T>() ?? throw new InvalidOperationException("Máy chủ không phản hồi dữ liệu.");
    }

    private async Task SendAsync(HttpMethod method, string path, object? body = null)
    {
        using var request = await CreateRequestAsync(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await httpClient.SendAsync(request);
        if (response.StatusCode == HttpStatusCode.Unauthorized && await RetryWithRefreshAsync(response))
        {
            using var retry = await CreateRequestAsync(method, path);
            if (body is not null) retry.Content = JsonContent.Create(body);
            using var retryResponse = await httpClient.SendAsync(retry);
            await EnsureSuccessAsync(retryResponse);
            return;
        }
        await EnsureSuccessAsync(response);
    }

    private async Task<T> SendAndReadAsync<T>(HttpMethod method, string path, object? body = null)
    {
        using var request = await CreateRequestAsync(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await httpClient.SendAsync(request);
        if (response.StatusCode == HttpStatusCode.Unauthorized && await RetryWithRefreshAsync(response))
        {
            using var retry = await CreateRequestAsync(method, path);
            if (body is not null) retry.Content = JsonContent.Create(body);
            using var retryResponse = await httpClient.SendAsync(retry);
            await EnsureSuccessAsync(retryResponse);
            return await retryResponse.Content.ReadFromJsonAsync<T>() ?? throw new InvalidOperationException("Máy chủ không phản hồi dữ liệu.");
        }
        await EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<T>() ?? throw new InvalidOperationException("Máy chủ không phản hồi dữ liệu.");
    }

    private async Task<bool> RetryWithRefreshAsync(HttpResponseMessage response)
    {
        var token = await authService.RefreshAccessTokenAsync();
        // Làm mới thất bại thì phiên đã bị xóa: báo rõ cần đăng nhập lại, không đọc tiếp phản hồi 401.
        if (string.IsNullOrWhiteSpace(token))
            throw new InvalidOperationException("Phiên làm việc đã hết hạn. Vui lòng đăng nhập lại.");
        response.Dispose();
        return true;
    }

    private async Task<HttpRequestMessage> CreateRequestAsync(HttpMethod method, string path)
    {
        var token = await authService.GetAccessTokenAsync();
        if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("Phiên làm việc đã hết hạn. Vui lòng đăng nhập lại.");
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;
        var raw = await response.Content.ReadAsStringAsync();
        var friendlyMessage = ExtractFriendlyMessage(raw, response.StatusCode);
        throw new InvalidOperationException(friendlyMessage);
    }

    private static string ExtractFriendlyMessage(string? raw, HttpStatusCode status)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return status switch
            {
                HttpStatusCode.BadRequest => "Dữ liệu gửi lên chưa hợp lệ. Vui lòng kiểm tra lại thông tin.",
                HttpStatusCode.Unauthorized => "Phiên làm việc đã hết hạn. Vui lòng đăng nhập lại.",
                HttpStatusCode.Forbidden => "Bạn không có quyền thực hiện thao tác này.",
                HttpStatusCode.NotFound => "Không tìm thấy dữ liệu yêu cầu trên hệ thống.",
                HttpStatusCode.Conflict => "Thông tin này đã tồn tại trong hệ thống.",
                HttpStatusCode.InternalServerError => "Máy chủ đang gặp sự cố xử lý. Vui lòng thử lại sau.",
                _ => $"Thao tác không thành công (Mã lỗi: {(int)status})."
            };
        }

        try
        {
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;

            // 1. Kiểm tra ProblemDetails dạng "errors": { "field": ["err1", "err2"] }
            if (root.TryGetProperty("errors", out var errorsProp) && errorsProp.ValueKind == JsonValueKind.Object)
            {
                var errorList = new List<string>();
                foreach (var prop in errorsProp.EnumerateObject())
                {
                    if (prop.Value.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in prop.Value.EnumerateArray())
                        {
                            var text = item.GetString();
                            if (!string.IsNullOrWhiteSpace(text))
                            {
                                if (text.Contains("The Garden field is required", StringComparison.OrdinalIgnoreCase))
                                    errorList.Add("Vui lòng chọn Vườn sâm hợp lệ.");
                                else if (text.Contains("is required", StringComparison.OrdinalIgnoreCase))
                                    errorList.Add($"Trường '{prop.Name}' không được để trống.");
                                else
                                    errorList.Add(text);
                            }
                        }
                    }
                    else if (prop.Value.ValueKind == JsonValueKind.String)
                    {
                        var text = prop.Value.GetString();
                        if (!string.IsNullOrWhiteSpace(text)) errorList.Add(text);
                    }
                }

                if (errorList.Count > 0)
                {
                    return string.Join("\n• ", errorList.Prepend("Vui lòng kiểm tra lại:"));
                }
            }

            // 2. Kiểm tra "detail"
            if (root.TryGetProperty("detail", out var detailProp) && detailProp.ValueKind == JsonValueKind.String)
            {
                var detail = detailProp.GetString();
                if (!string.IsNullOrWhiteSpace(detail)) return detail;
            }

            // 3. Kiểm tra "message"
            if (root.TryGetProperty("message", out var msgProp) && msgProp.ValueKind == JsonValueKind.String)
            {
                var msg = msgProp.GetString();
                if (!string.IsNullOrWhiteSpace(msg)) return msg;
            }

            // 4. Kiểm tra "title"
            if (root.TryGetProperty("title", out var titleProp) && titleProp.ValueKind == JsonValueKind.String)
            {
                var title = titleProp.GetString();
                // Bỏ qua tiêu đề mặc định tiếng Anh của ProblemDetails ("Not Found", "Bad Request"...) để dùng thông báo tiếng Việt bên dưới.
                using var standard = new HttpResponseMessage(status);
                if (!string.IsNullOrWhiteSpace(title) && !title.Contains("validation errors occurred", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(title, standard.ReasonPhrase, StringComparison.OrdinalIgnoreCase))
                    return title;
            }
        }
        catch
        {
            // Không phải JSON, xử lý raw string ở dưới
        }

        // Nếu chuỗi ngắn và không chứa dấu hiệu JSON/HTML thì hiển thị trực tiếp
        var trimmed = raw.Trim();
        if (!trimmed.StartsWith("{") && !trimmed.StartsWith("<") && trimmed.Length < 300)
        {
            return trimmed;
        }

        return status switch
        {
            HttpStatusCode.BadRequest => "Dữ liệu nhập vào chưa hợp lệ. Vui lòng kiểm tra lại các trường.",
            HttpStatusCode.Unauthorized => "Phiên làm việc đã hết hạn. Vui lòng đăng nhập lại.",
            HttpStatusCode.Forbidden => "Bạn không có quyền thực hiện thao tác này.",
            HttpStatusCode.NotFound => "Không tìm thấy dữ liệu trên hệ thống.",
            HttpStatusCode.Conflict => "Thông tin này đã tồn tại trong hệ thống.",
            HttpStatusCode.InternalServerError => "Máy chủ đang gặp sự cố. Vui lòng thử lại sau.",
            _ => "Thao tác không thành công. Vui lòng thử lại sau."
        };
    }
}
