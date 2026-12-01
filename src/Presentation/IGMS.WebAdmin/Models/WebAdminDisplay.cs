namespace IGMS.WebAdmin.Models;

/// <summary>Chuyển đổi mã vai trò, trạng thái và loại thiết bị sang nhãn tiếng Việt hiển thị trên giao diện.</summary>
public static class WebAdminDisplay
{
    public static string RoleLabel(string? role) => role?.Trim() switch
    {
        "SystemAdmin" => "Quản trị hệ thống",
        "FarmManager" => "Quản lý vùng trồng",
        "Farmer" => "Nông hộ",
        "No Role" or null or "" => "Chưa phân quyền",
        _ => role
    };

    public static string DeviceTypeLabel(string? deviceType) => deviceType?.Trim() switch
    {
        "SensorNode" or "Sensor" => "Cảm biến môi trường",
        "Actuator" or "ActuatorNode" => "Bộ điều khiển tưới",
        "Gateway" => "Cổng kết nối (Gateway)",
        "Valve" => "Van điều khiển",
        null or "" => "Thiết bị",
        _ => deviceType
    };

    public static string DeviceStatusLabel(string? status) => status?.Trim() switch
    {
        "Online" or "Active" => "Đang kết nối",
        "Offline" or "Inactive" => "Mất kết nối",
        "Disabled" => "Ngừng sử dụng",
        "Maintenance" => "Đang bảo trì",
        "Pending" or null or "" => "Chờ kết nối",
        _ => status
    };

    public static string AuditActionLabel(string? action) => action?.Trim().ToUpperInvariant() switch
    {
        "CREATE" => "Tạo mới",
        "UPDATE" => "Cập nhật",
        "DELETE" => "Xóa",
        "AUTH" => "Xác thực",
        "WARN" => "Cảnh báo",
        "GARDENSTAFF" => "Nhân sự vườn",
        null or "" => "Khác",
        _ => action!
    };
}
