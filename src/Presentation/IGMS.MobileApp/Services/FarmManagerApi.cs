using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using IGMS.MobileApp.Models;
using Microsoft.Extensions.DependencyInjection;

namespace IGMS.MobileApp.Services;

/// <summary>Lỗi từ WebApi kèm cờ để màn hình hỏi xác nhận rồi gửi lại.</summary>
public sealed class ApiException(HttpStatusCode status, string message, bool requiresHoldConfirmation, bool requiresReassignmentConfirmation)
    : InvalidOperationException(message)
{
    public HttpStatusCode Status { get; } = status;
    public bool RequiresHoldConfirmation { get; } = requiresHoldConfirmation;
    public bool RequiresReassignmentConfirmation { get; } = requiresReassignmentConfirmation;
}

public sealed class ApiMessage
{
    public string? Message { get; set; }
    public bool Synced { get; set; }
}

/// <summary>
/// Mọi lời gọi IGMS.WebApi của vai trò FarmManager trên điện thoại.
/// Dùng chung HttpClient (địa chỉ theo <see cref="ApiEndpoint"/>) và token JWT của AuthService.
/// </summary>
public sealed class FarmManagerApi(HttpClient httpClient, AuthService authService)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static FarmManagerApi Resolve(AuthService authService) =>
        IPlatformApplication.Current?.Services.GetService<FarmManagerApi>()
        ?? new FarmManagerApi(IPlatformApplication.Current?.Services.GetService<HttpClient>()
            ?? new HttpClient { BaseAddress = ApiEndpoint.Resolve() }, authService);

    public Uri? BaseAddress => httpClient.BaseAddress;

    #region Tưới

    public Task<IrrigationOverviewModel> GetIrrigationOverviewAsync() =>
        GetAsync<IrrigationOverviewModel>("api/manager/irrigation/overview");

    public Task<List<IrrigationCommandItem>> GetRecentCommandsAsync(string? deviceCode = null, int take = 20) =>
        GetAsync<List<IrrigationCommandItem>>($"api/manager/irrigation/commands?take={take}"
            + (string.IsNullOrWhiteSpace(deviceCode) ? "" : $"&deviceId={Uri.EscapeDataString(deviceCode)}"));

    /// <summary>Bật (ON) hoặc tắt (OFF) tưới tay. Thiết bị đang tạm dừng tưới cần confirmHold = true.</summary>
    public Task<IrrigationCommandReply> SendManualIrrigationAsync(int gardenId, string deviceCode, string action, int durationSec, bool confirmHold = false) =>
        SendAsync<IrrigationCommandReply>(HttpMethod.Post, "api/manager/irrigation/manual",
            new { gardenId, deviceId = deviceCode, relayId = 1, action, durationSec, confirmHold },
            idempotencyKey: Guid.NewGuid().ToString());

    public Task<IrrigationCommandReply> SendRelayCommandAsync(int gardenId, string deviceCode, int relayId, string action, int durationSec) =>
        SendAsync<IrrigationCommandReply>(HttpMethod.Post, "api/irrigation/trigger",
            new { gardenId, deviceId = deviceCode, relayId, action, durationSec },
            idempotencyKey: Guid.NewGuid().ToString());

    public Task<ApiMessage> UpdateLightThresholdAsync(int gardenId, string deviceCode, double low, double high, bool autoEnabled) =>
        SendAsync<ApiMessage>(HttpMethod.Post, "api/irrigation/light-threshold",
            new { gardenId, deviceId = deviceCode, lowThreshold = low, highThreshold = high, isAutoLightEnabled = autoEnabled });

    public Task<IrrigationCommandReply> GetCommandStatusAsync(string commandId) =>
        GetAsync<IrrigationCommandReply>($"api/Irrigation/commands/{Uri.EscapeDataString(commandId)}");

    public Task<ApiMessage> CreateRuleAsync(RuleUpsertRequest request) =>
        SendAsync<ApiMessage>(HttpMethod.Post, "api/manager/irrigation/rules", request);

    public Task<ApiMessage> UpdateRuleAsync(int id, RuleUpsertRequest request) =>
        SendAsync<ApiMessage>(HttpMethod.Put, $"api/manager/irrigation/rules/{id}", request);

    public Task<ApiMessage> ToggleRuleAsync(int id) =>
        SendAsync<ApiMessage>(HttpMethod.Post, $"api/manager/irrigation/rules/{id}/toggle");

    public Task<ApiMessage> SyncRuleAsync(int id) =>
        SendAsync<ApiMessage>(HttpMethod.Post, $"api/manager/irrigation/rules/{id}/sync");

    public Task<ApiMessage> DeleteRuleAsync(int id) =>
        SendAsync<ApiMessage>(HttpMethod.Delete, $"api/manager/irrigation/rules/{id}");

    public Task<ApiMessage> AssignRuleAsync(int deviceId, int? ruleId) =>
        SendAsync<ApiMessage>(HttpMethod.Put, $"api/manager/irrigation/devices/{deviceId}/rule", new { ruleId });

    public Task<ApiMessage> SetDeviceModeAsync(int deviceId, DeviceModeRequest request) =>
        SendAsync<ApiMessage>(HttpMethod.Put, $"api/manager/irrigation/devices/{deviceId}/mode", request);

    public Task<ApiMessage> SetupTemplatesAsync() =>
        SendAsync<ApiMessage>(HttpMethod.Post, "api/manager/irrigation/templates");

    public Task<ApiMessage> UpdateStageRuleAsync(int id, StageRuleRequest request) =>
        SendAsync<ApiMessage>(HttpMethod.Put, $"api/manager/irrigation/stage-rules/{id}", request);

    public Task<ApiMessage> SaveGuardsAsync(GuardSettingsRequest request) =>
        SendAsync<ApiMessage>(HttpMethod.Put, "api/manager/irrigation/guards", request);

    public Task<List<DiseaseRecordItem>> GetDiseasesAsync(int parcelId) =>
        GetAsync<List<DiseaseRecordItem>>($"api/manager/irrigation/parcels/{parcelId}/diseases");

    public Task<ApiMessage> AddDiseaseAsync(int parcelId, DiseaseRequest request) =>
        SendAsync<ApiMessage>(HttpMethod.Post, $"api/manager/irrigation/parcels/{parcelId}/diseases", request);

    public Task<ApiMessage> ResolveDiseaseAsync(int parcelId, long id, string? note) =>
        SendAsync<ApiMessage>(HttpMethod.Post, $"api/manager/irrigation/parcels/{parcelId}/diseases/{id}/resolve", new { note });

    #endregion

    #region Số đo

    public async Task<List<TelemetryReading>> GetLatestTelemetryAsync() =>
        (await GetAsync<List<LatestTelemetryWire>>("api/Telemetry/latest")).Select(item => item.ToReading()).ToList();

    #endregion

    #region Báo cáo, cảnh báo, thông báo

    public Task<ReportScopeModel> GetReportScopeAsync() => GetAsync<ReportScopeModel>("api/manager/reports/scope");

    public Task<ManagerMonitoringTotalsModel> GetMonitoringOverviewAsync() =>
        GetAsync<ManagerMonitoringTotalsModel>("api/manager/monitoring/overview");

    public Task<ReportSummaryModel> GetReportSummaryAsync(DateTime fromUtc, DateTime toUtc, int? gardenId, int? parcelId) =>
        GetAsync<ReportSummaryModel>("api/manager/reports/summary" + ReportQuery(fromUtc, toUtc, gardenId, parcelId));

    public Task<ReportSeriesModel> GetReportSeriesAsync(DateTime fromUtc, DateTime toUtc, int? gardenId, int? parcelId) =>
        GetAsync<ReportSeriesModel>("api/manager/reports/series" + ReportQuery(fromUtc, toUtc, gardenId, parcelId));

    public Task<List<ParcelClimateProfileModel>> GetParcelClimateProfilesAsync(int parcelId) =>
        GetAsync<List<ParcelClimateProfileModel>>($"api/parcels/{parcelId}/climate/profiles");

    public Task<ParcelClimateProfileModel> CreateParcelClimateProfileAsync(int parcelId, ParcelClimateProfileRequestModel request) =>
        SendAsync<ParcelClimateProfileModel>(HttpMethod.Post, $"api/parcels/{parcelId}/climate/profiles", request);

    public Task<ParcelClimateDailyModel> GetParcelClimateDailyAsync(int parcelId, DateOnly date) =>
        GetAsync<ParcelClimateDailyModel>($"api/parcels/{parcelId}/climate/daily?date={date:yyyy-MM-dd}");

    public Task<ParcelAlertPage> GetParcelAlertsAsync(int parcelId, bool? acknowledged, string? search, int page = 1, int pageSize = 20)
    {
        var query = $"?page={page}&pageSize={pageSize}";
        if (acknowledged.HasValue) query += $"&acknowledged={(acknowledged.Value ? "true" : "false")}";
        if (!string.IsNullOrWhiteSpace(search)) query += $"&q={Uri.EscapeDataString(search.Trim())}";
        return GetAsync<ParcelAlertPage>($"api/manager/parcels/{parcelId}/alerts{query}");
    }

    public Task AcknowledgeParcelAlertAsync(int parcelId, long alertId, bool resolved = true) =>
        SendAsync(HttpMethod.Post, $"api/manager/parcels/{parcelId}/alerts/{alertId}/acknowledge?resolved={(resolved ? "true" : "false")}");

    public Task<NotificationPageModel> GetNotificationsAsync(int page = 1, int pageSize = 20) =>
        GetAsync<NotificationPageModel>($"api/notifications?page={page}&pageSize={pageSize}");

    public async Task<int> GetUnreadNotificationCountAsync() =>
        (await GetAsync<UnreadCountModel>("api/notifications/unread-count")).Count;

    public Task MarkNotificationReadAsync(string id) => SendAsync(HttpMethod.Post, $"api/notifications/{Uri.EscapeDataString(id)}/read");

    public Task MarkAllNotificationsReadAsync() => SendAsync(HttpMethod.Post, "api/notifications/read-all");

    private static string ReportQuery(DateTime fromUtc, DateTime toUtc, int? gardenId, int? parcelId)
    {
        var query = $"?from={Uri.EscapeDataString(fromUtc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture))}"
            + $"&to={Uri.EscapeDataString(toUtc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture))}";
        if (gardenId.HasValue) query += $"&gardenId={gardenId.Value}";
        if (parcelId.HasValue) query += $"&parcelId={parcelId.Value}";
        return query;
    }

    #endregion

    #region Nhân sự và phân công lô

    public Task<GardenStaffModel> GetGardenStaffAsync(int gardenId) => GetAsync<GardenStaffModel>($"api/gardens/{gardenId}/staff");

    public Task<List<StaffCandidateItem>> GetFarmerCandidatesAsync(int gardenId, string? search) =>
        GetAsync<List<StaffCandidateItem>>($"api/gardens/{gardenId}/staff/farmer-candidates"
            + (string.IsNullOrWhiteSpace(search) ? "" : $"?search={Uri.EscapeDataString(search.Trim())}"));

    public Task<ApiMessage> AddFarmerAsync(int gardenId, string userId) =>
        SendAsync<ApiMessage>(HttpMethod.Post, $"api/gardens/{gardenId}/farmers", new { userId });

    public Task<ApiMessage> RemoveFarmerAsync(int gardenId, string userId) =>
        SendAsync<ApiMessage>(HttpMethod.Delete, $"api/gardens/{gardenId}/farmers/{Uri.EscapeDataString(userId)}");

    public Task<ApiMessage> InviteFarmerAsync(int gardenId, string fullName, string email) =>
        SendAsync<ApiMessage>(HttpMethod.Post, $"api/gardens/{gardenId}/farmers/invite", new { fullName, email });

    public Task<List<ParcelWithAssignment>> GetParcelsWithAssignmentAsync() => GetAsync<List<ParcelWithAssignment>>("api/Parcels");

    public Task<List<EligibleFarmerItem>> GetEligibleFarmersAsync() => GetAsync<List<EligibleFarmerItem>>("api/Parcels/eligible-farmers");

    public Task SetParcelFarmerAsync(int parcelId, string? farmerId, long? expectedAssignmentId) =>
        SendAsync(HttpMethod.Put, $"api/Parcels/{parcelId}/farmer-assignment", new { farmerId, expectedAssignmentId });

    public Task<CurrentUser> GetCurrentUserAsync() => GetAsync<CurrentUser>("api/Auth/me");

    #endregion

    #region HTTP

    private async Task<T> GetAsync<T>(string path)
    {
        using var response = await SendRawAsync(HttpMethod.Get, path, null, null);
        await EnsureSuccessAsync(response, path, httpClient.BaseAddress);
        return await response.Content.ReadFromJsonAsync<T>(Json)
            ?? throw new InvalidOperationException("Máy chủ không trả về dữ liệu.");
    }

    private async Task SendAsync(HttpMethod method, string path, object? body = null)
    {
        using var response = await SendRawAsync(method, path, body, null);
        await EnsureSuccessAsync(response, path, httpClient.BaseAddress);
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body = null, string? idempotencyKey = null) where T : new()
    {
        using var response = await SendRawAsync(method, path, body, idempotencyKey);
        await EnsureSuccessAsync(response, path, httpClient.BaseAddress);
        if (response.StatusCode == HttpStatusCode.NoContent) return new T();
        var raw = await response.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(raw)) return new T();
        return JsonSerializer.Deserialize<T>(raw, Json) ?? new T();
    }

    private async Task<HttpResponseMessage> SendRawAsync(HttpMethod method, string path, object? body, string? idempotencyKey)
    {
        HttpResponseMessage response;
        try
        {
            response = await httpClient.SendAsync(await CreateRequestAsync(method, path, body, idempotencyKey, null));
            if (response.StatusCode != HttpStatusCode.Unauthorized) return response;

            response.Dispose();
            var token = await authService.RefreshAccessTokenAsync();
            if (string.IsNullOrWhiteSpace(token))
                throw new ApiException(HttpStatusCode.Unauthorized, "Phiên làm việc đã hết hạn. Vui lòng đăng nhập lại.", false, false);
            return await httpClient.SendAsync(await CreateRequestAsync(method, path, body, idempotencyKey, token));
        }
        catch (HttpRequestException)
        {
            throw new InvalidOperationException($"Không kết nối được máy chủ IGMS ({httpClient.BaseAddress}). Kiểm tra mạng hoặc địa chỉ máy chủ trong mục Thêm → Máy chủ API.");
        }
        catch (TaskCanceledException)
        {
            throw new InvalidOperationException("Máy chủ phản hồi quá lâu. Nếu dùng máy chủ cloud, đợi khoảng 1 phút để máy chủ khởi động rồi thử lại.");
        }
    }

    private async Task<HttpRequestMessage> CreateRequestAsync(HttpMethod method, string path, object? body, string? idempotencyKey, string? token)
    {
        token ??= await authService.GetAccessTokenAsync();
        if (string.IsNullOrWhiteSpace(token))
            throw new ApiException(HttpStatusCode.Unauthorized, "Phiên làm việc đã hết hạn. Vui lòng đăng nhập lại.", false, false);
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (!string.IsNullOrEmpty(idempotencyKey)) request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        if (body != null) request.Content = JsonContent.Create(body, options: Json);
        return request;
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, string path, Uri? baseAddress)
    {
        if (response.IsSuccessStatusCode) return;
        var raw = await response.Content.ReadAsStringAsync();
        if (response.StatusCode == HttpStatusCode.NotFound && string.IsNullOrWhiteSpace(raw))
        {
            // 404 không có nội dung: WebApi đang chạy chưa có đường dẫn này (bản cũ, chưa build/deploy lại).
            var route = path.Split('?')[0];
            throw new ApiException(HttpStatusCode.NotFound,
                $"Máy chủ {baseAddress} chưa có API {route}. Hãy dừng, build và chạy lại IGMS.WebApi (hoặc deploy lại bản WebApi mới) rồi thử lại.",
                false, false);
        }
        string? message = null;
        bool hold = false, reassign = false;
        try
        {
            using var document = JsonDocument.Parse(raw);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                hold = root.TryGetProperty("requiresHoldConfirmation", out var holdFlag) && holdFlag.ValueKind == JsonValueKind.True;
                reassign = root.TryGetProperty("requiresReassignmentConfirmation", out var reassignFlag) && reassignFlag.ValueKind == JsonValueKind.True;
                message = ReadString(root, "message") ?? ReadString(root, "detail") ?? ReadErrors(root) ?? ReadString(root, "title");
            }
        }
        catch (JsonException)
        {
            var trimmed = raw.Trim();
            if (trimmed.Length is > 0 and < 300 && !trimmed.StartsWith('<')) message = trimmed;
        }

        message ??= response.StatusCode switch
        {
            HttpStatusCode.BadRequest => "Dữ liệu gửi lên chưa hợp lệ.",
            HttpStatusCode.Unauthorized => "Phiên làm việc đã hết hạn. Vui lòng đăng nhập lại.",
            HttpStatusCode.Forbidden => "Bạn không có quyền thực hiện thao tác này.",
            HttpStatusCode.NotFound => "Không tìm thấy dữ liệu (máy chủ có thể chưa cập nhật bản API mới).",
            HttpStatusCode.Conflict => "Dữ liệu đã thay đổi. Tải lại rồi thử lại.",
            HttpStatusCode.ServiceUnavailable => "Chức năng đang tạm khóa trên máy chủ.",
            _ => $"Thao tác không thành công (mã {(int)response.StatusCode})."
        };
        throw new ApiException(response.StatusCode, message, hold, reassign);
    }

    private static string? ReadString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()
            : null;

    private static string? ReadErrors(JsonElement root)
    {
        if (!root.TryGetProperty("errors", out var errors) || errors.ValueKind != JsonValueKind.Object) return null;
        var list = new List<string>();
        foreach (var property in errors.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.Array) continue;
            foreach (var item in property.Value.EnumerateArray())
                if (item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString())) list.Add(item.GetString()!);
        }
        return list.Count == 0 ? null : string.Join("\n", list);
    }

    #endregion
}
