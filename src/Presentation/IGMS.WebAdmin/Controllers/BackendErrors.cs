namespace IGMS.WebAdmin.Controllers;

/// <summary>
/// Nhận biết lỗi khi gọi máy chủ dữ liệu (IGMS.WebApi) để controller báo câu thân thiện
/// thay vì để lỗi rơi ra trang lỗi hệ thống.
/// </summary>
internal static class BackendErrors
{
    /// <summary>
    /// Mất kết nối, quá thời gian chờ, hoặc phản hồi không đọc được (ví dụ API trả HTML thay cho JSON).
    /// </summary>
    public static bool IsBackendFailure(Exception exception) =>
        exception is HttpRequestException
            or TaskCanceledException
            or System.Text.Json.JsonException
            or NotSupportedException;
}
