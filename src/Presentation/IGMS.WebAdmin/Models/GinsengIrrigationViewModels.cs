using IGMS.Domain.Entities;
using IGMS.Domain.Ginseng;

namespace IGMS.WebAdmin.Models;

/// <summary>Dữ liệu phần "chính sách tưới sâm Ngọc Linh" của trang Cấu hình luật tưới.</summary>
public sealed class GinsengIrrigationPageViewModel
{
    public DateTime LocalNow { get; init; }
    /// <summary>Giai đoạn theo tháng của lô trồng chính (không tính vườn ươm, mới trồng, bệnh).</summary>
    public string CurrentStage { get; init; } = GinsengGrowthStages.Dormancy;
    public string SeasonLabel { get; init; } = "";
    public bool HasTemplates { get; init; }
    public IReadOnlyList<IrrigationRule> StageRules { get; init; } = Array.Empty<IrrigationRule>();
    public IReadOnlyDictionary<string, IrrigationGuardSetting> Guards { get; init; } = new Dictionary<string, IrrigationGuardSetting>();
    /// <summary>Thiết bị ESP32 trong phạm vi quản lý; chỉ thiết bị mới nhận quy tắc tưới.</summary>
    public IReadOnlyList<GinsengDeviceRow> Devices { get; init; } = Array.Empty<GinsengDeviceRow>();
    public IReadOnlyList<GinsengHoldRow> Holds { get; init; } = Array.Empty<GinsengHoldRow>();
    /// <summary>Quy tắc tùy chỉnh của quản lý để chọn khi thiết bị ở chế độ thủ công.</summary>
    public IReadOnlyList<IrrigationRule> CustomRules { get; init; } = Array.Empty<IrrigationRule>();
    /// <summary>Khuyến nghị chỉ đọc cho từng thiết bị, lấy từ telemetry và quy tắc hiện hành.</summary>
    public IReadOnlyList<IrrigationAdviceRow> IrrigationAdvice { get; init; } = Array.Empty<IrrigationAdviceRow>();

    public int AutoCount => Devices.Count(device => device.IsAuto);
    public int ManualCount => Devices.Count(device => device.RuleId.HasValue && !device.IsAuto);
    public int UnassignedCount => Devices.Count(device => !device.RuleId.HasValue);
    public int HeldDeviceCount => Holds.Select(hold => hold.DeviceId).Distinct().Count();

    public IrrigationRule? StageRule(string stage) => StageRules.Where(rule => rule.GrowthStage == stage).OrderBy(rule => rule.Id).FirstOrDefault();

    public IrrigationGuardSetting Guard(string type) => Guards.TryGetValue(type, out var guard) ? guard : GinsengGuardDefaults.Create("", type, enabled: false);
}

public sealed class GinsengDeviceRow
{
    public int DeviceId { get; init; }
    public string DeviceCode { get; init; } = "";
    public int GardenId { get; init; }
    public string GardenName { get; init; } = "";
    public int? ParcelId { get; init; }
    public string? ParcelName { get; init; }
    public string ParcelType { get; init; } = GinsengParcelTypes.Main;
    public DateTime? PlantedOn { get; init; }
    public int? RuleId { get; init; }
    public string? RuleName { get; init; }
    public bool RuleEnabled { get; init; }
    /// <summary>Đang dùng quy tắc mẫu "Sâm NL" (server tự đổi theo giai đoạn).</summary>
    public bool IsAuto { get; init; }
    /// <summary>Giai đoạn tính từ lô chứa thiết bị (dùng khi bật tự động).</summary>
    public string Stage { get; init; } = "";
    public IReadOnlyList<string> Diseases { get; init; } = Array.Empty<string>();
    public IReadOnlyList<GinsengHoldRow> Holds { get; init; } = Array.Empty<GinsengHoldRow>();
}

public sealed class IrrigationAdviceRow
{
    public int DeviceId { get; init; }
    public int? ParcelId { get; init; }
    public string DeviceCode { get; init; } = "";
    public string GardenName { get; init; } = "";
    public string ParcelName { get; init; } = "";
    public IrrigationAdviceStatus Status { get; init; }
    public double? SoilMoisture { get; init; }
    public DateTime? SampleAtLocal { get; init; }
    public string? DataSourceLabel { get; init; }
    public string? RuleName { get; init; }
    public double? DryThreshold { get; init; }
    public double? WetThreshold { get; init; }
    public string? HoldReason { get; init; }
    public bool ReadFailed { get; init; }
}

public sealed class GinsengHoldRow
{
    public long Id { get; init; }
    public int DeviceId { get; init; }
    public string DeviceCode { get; init; } = "";
    public int? ParcelId { get; init; }
    public string ParcelName { get; init; } = "";
    public int GardenId { get; init; }
    public string GardenName { get; init; } = "";
    public string GuardType { get; init; } = "";
    public string Reason { get; init; } = "";
    public DateTime StartedAtLocal { get; init; }
    public string ReleaseText { get; init; } = "";
}

/// <summary>Tình trạng một lô dùng trên trang Tổng quan và Quản lý lô.</summary>
public sealed class ParcelHealthItem
{
    public int ParcelId { get; init; }
    public string ParcelName { get; init; } = "";
    public string GardenName { get; init; } = "";
    public IReadOnlyList<ParcelHealthDisease> Diseases { get; init; } = Array.Empty<ParcelHealthDisease>();
    public IReadOnlyList<string> HoldReasons { get; init; } = Array.Empty<string>();
    public bool HasDisease => Diseases.Count > 0;
    public bool IsHeld => HoldReasons.Count > 0;
}

public sealed record ParcelHealthDisease(string Name, DateTime DetectedOn, int? AffectedPlants);

/// <summary>Biểu mẫu "Điều kiện tự dừng tưới".</summary>
public sealed class GinsengGuardSettingsInput
{
    public bool RootRotEnabled { get; set; }
    public double RootRotHumidity { get; set; } = 95;
    public int RootRotMinutes { get; set; } = 120;
    public double RootRotSoil { get; set; } = 80;
    public double RootRotRelease { get; set; } = 90;
    public bool LeafEnabled { get; set; }
    public int LeafStartHour { get; set; } = 18;
    public int LeafEndHour { get; set; } = 6;
    public double LeafHumidity { get; set; } = 90;
    public double LeafRelease { get; set; } = 85;
    public bool FrostEnabled { get; set; }
    public double FrostTemperature { get; set; } = 8;
    public double FrostRelease { get; set; } = 10;
}

/// <summary>Giá trị mặc định của ba điều kiện tự dừng tưới (đề xuất, quản lý chỉnh được).</summary>
public static class GinsengGuardDefaults
{
    public static IrrigationGuardSetting Create(string ownerUserId, string type, bool enabled) => type switch
    {
        IrrigationGuardTypes.RootRot => new IrrigationGuardSetting
        {
            OwnerUserId = ownerUserId, GuardType = type, IsEnabled = enabled,
            TriggerValue = 95, SecondaryValue = 80, ReleaseValue = 90, SustainMinutes = 120
        },
        IrrigationGuardTypes.LeafDisease => new IrrigationGuardSetting
        {
            OwnerUserId = ownerUserId, GuardType = type, IsEnabled = enabled,
            TriggerValue = 90, ReleaseValue = 85, StartHour = 18, EndHour = 6
        },
        _ => new IrrigationGuardSetting
        {
            OwnerUserId = ownerUserId, GuardType = IrrigationGuardTypes.Frost, IsEnabled = enabled,
            TriggerValue = 8, ReleaseValue = 10
        }
    };

    public static string ReleaseText(IrrigationGuardSetting? setting) => setting?.GuardType switch
    {
        IrrigationGuardTypes.RootRot => $"mở lại khi không khí < {setting.ReleaseValue:0}%" + (setting.SecondaryValue.HasValue ? $" và đất < {setting.SecondaryValue.Value:0}%" : ""),
        IrrigationGuardTypes.LeafDisease => $"mở lại sau {setting.EndHour:00}h và không khí < {setting.ReleaseValue:0}%",
        IrrigationGuardTypes.Frost => $"mở lại khi ≥ {setting.ReleaseValue:0.#}°C",
        _ => "mở lại khi hết nguy cơ"
    };
}
