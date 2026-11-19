namespace IGMS.Domain.Entities;

/// <summary>
/// Một lần tạm dừng tưới tự động của một thiết bị do điều kiện phòng bệnh.
/// Còn hiệu lực khi <see cref="EndedAt"/> là null.
/// </summary>
public sealed class IrrigationHold
{
    public long Id { get; set; }
    public int DeviceId { get; set; }
    public Device Device { get; set; } = null!;
    public int GardenId { get; set; }
    public int? ParcelId { get; set; }
    public string GuardType { get; set; } = string.Empty;
    /// <summary>Lý do hiển thị, kèm số đo lúc khóa.</summary>
    public string Reason { get; set; } = string.Empty;
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public string? EndReason { get; set; }
    /// <summary>Số lần quản lý xác nhận tưới tay trong lúc đang khóa.</summary>
    public int ManualOverrideCount { get; set; }
    public DateTime? LastManualOverrideAt { get; set; }
    public string? LastManualOverrideBy { get; set; }
}
