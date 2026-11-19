namespace IGMS.Domain.Entities;

/// <summary>
/// Một điều kiện tự dừng tưới (phòng thối củ, phòng bệnh lá, phòng sương muối) của một quản lý.
/// Áp dụng cho các thiết bị đang dùng quy tắc của quản lý đó.
/// </summary>
public sealed class IrrigationGuardSetting
{
    public int Id { get; set; }
    public string OwnerUserId { get; set; } = string.Empty;
    /// <summary>Xem <c>IGMS.Domain.Ginseng.IrrigationGuardTypes</c>.</summary>
    public string GuardType { get; set; } = string.Empty;
    public bool IsEnabled { get; set; }
    /// <summary>RootRot: ẩm không khí (%); LeafDisease: ẩm không khí (%); Frost: nhiệt độ (°C).</summary>
    public double TriggerValue { get; set; }
    /// <summary>RootRot: độ ẩm đất gây úng (%). Không dùng cho loại khác.</summary>
    public double? SecondaryValue { get; set; }
    /// <summary>Giá trị để mở lại tưới (trễ so với TriggerValue để van không bật tắt liên tục).</summary>
    public double ReleaseValue { get; set; }
    /// <summary>RootRot: số phút ẩm không khí phải vượt ngưỡng liên tục.</summary>
    public int SustainMinutes { get; set; }
    /// <summary>LeafDisease: giờ bắt đầu và kết thúc khung không tưới (giờ Việt Nam, 0–23).</summary>
    public int? StartHour { get; set; }
    public int? EndHour { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
