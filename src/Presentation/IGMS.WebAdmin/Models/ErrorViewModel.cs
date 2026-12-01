namespace IGMS.WebAdmin.Models;

public class ErrorViewModel
{
    public string? RequestId { get; set; }

    public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);

    /// <summary>Mã HTTP của lỗi (400, 403, 404, 500...).</summary>
    public int StatusCode { get; set; } = 500;

    /// <summary>Tiêu đề lỗi do web soạn, hiển thị cho người dùng.</summary>
    public string Title { get; set; } = "Hệ thống đang gặp sự cố";

    /// <summary>Lời giải thích và việc người dùng nên làm tiếp.</summary>
    public string Message { get; set; } = "Dữ liệu của bạn chưa bị thay đổi. Vui lòng thử lại sau ít phút.";

    /// <summary>Kiểu màu: neutral (xám), warning (hổ phách), danger (đỏ).</summary>
    public string Tone { get; set; } = "danger";

    public string Icon { get; set; } = "bi-exclamation-triangle";

    public static ErrorViewModel For(int statusCode, string? requestId) => statusCode switch
    {
        400 => new ErrorViewModel
        {
            StatusCode = 400, RequestId = requestId, Tone = "warning", Icon = "bi-exclamation-circle",
            Title = "Yêu cầu chưa hợp lệ",
            Message = "Đường dẫn hoặc dữ liệu gửi lên không đúng. Hãy quay lại trang trước và thao tác lại từ giao diện."
        },
        401 or 403 => new ErrorViewModel
        {
            StatusCode = 403, RequestId = requestId, Tone = "warning", Icon = "bi-shield-lock",
            Title = "Bạn không có quyền xem mục này",
            Message = "Mục này không tồn tại hoặc chưa được phân công cho tài khoản của bạn. Liên hệ quản trị hệ thống nếu cần quyền."
        },
        404 => new ErrorViewModel
        {
            StatusCode = 404, RequestId = requestId, Tone = "neutral", Icon = "bi-search",
            Title = "Không tìm thấy nội dung này",
            Message = "Vườn, lô hoặc thiết bị có thể đã bị xóa, hoặc đường dẫn không đúng. Hãy quay lại danh sách và chọn lại."
        },
        429 => new ErrorViewModel
        {
            StatusCode = 429, RequestId = requestId, Tone = "warning", Icon = "bi-hourglass-split",
            Title = "Bạn thao tác quá nhanh",
            Message = "Vui lòng đợi vài giây rồi thử lại."
        },
        503 => new ErrorViewModel
        {
            StatusCode = 503, RequestId = requestId, Tone = "danger", Icon = "bi-cloud-slash",
            Title = "Máy chủ dữ liệu chưa phản hồi",
            Message = "Dữ liệu của bạn chưa bị thay đổi. Kiểm tra kết nối mạng rồi thử lại sau ít phút."
        },
        _ => new ErrorViewModel { StatusCode = statusCode >= 400 ? statusCode : 500, RequestId = requestId }
    };
}
