namespace IGMS.Application.DTOs;

/// <summary>Trạng thái dùng chung cho ô số đo, thiết bị và lô trên trang Tổng quan của FarmManager.</summary>
public static class MonitoringLevels
{
    public const string Ok = "ok";
    public const string Warning = "warning";
    public const string Critical = "critical";
    public const string NoData = "nodata";

    /// <summary>Thứ tự ưu tiên khi xếp: nguy cấp trước, rồi cảnh báo, chưa có dữ liệu, bình thường.</summary>
    public static int Rank(string? level) => level switch
    {
        Critical => 0,
        Warning => 1,
        NoData => 2,
        _ => 3
    };

    public static string Worst(params string[] levels) =>
        levels.Length == 0 ? Ok : levels.OrderBy(Rank).First();
}

/// <summary>Ngưỡng nhiệt độ, độ ẩm không khí và độ ẩm đất của một lô (từ hồ sơ ngưỡng / quy tắc tưới, hoặc mặc định cho sâm Ngọc Linh).</summary>
public sealed record MonitoringClimateLimits(
    double TemperatureHighWarning,
    double TemperatureHighCritical,
    double TemperatureLowWarning,
    double TemperatureLowCritical,
    double HumidityLowWarning,
    double HumidityLowCritical,
    double SoilOptimalLow = MonitoringRules.SoilOptimalLow,
    double SoilOptimalHigh = MonitoringRules.SoilOptimalHigh,
    double SoilCriticalLow = MonitoringRules.SoilCriticalLow,
    double SoilCriticalHigh = MonitoringRules.SoilCriticalHigh)
{
    /// <summary>15–25 °C là dải tối ưu; dưới 8 °C là ngưỡng sương muối. Ẩm không khí dưới 70 % cần chú ý, dưới 55 % là nguy cấp; ẩm đất mặc định 60–75 %.</summary>
    public static MonitoringClimateLimits Default { get; } = new(25, 30, 15, 8, 70, 55);
}

/// <summary>
/// Quy tắc phân loại của trang Tổng quan. Viết thuần (không truy cập CSDL) để kiểm thử được trong IGMS.DomainChecks.
/// </summary>
public static class MonitoringRules
{
    /// <summary>Thiết bị được coi là trực tuyến khi gửi dữ liệu trong 20 giây gần nhất (telemetry gửi mỗi 5 giây).</summary>
    public static readonly TimeSpan OnlineWindow = TimeSpan.FromSeconds(20);

    public const double SoilOptimalLow = 60;
    public const double SoilOptimalHigh = 75;
    public const double SoilCriticalLow = 50;
    public const double SoilCriticalHigh = 85;

    public static bool IsOnline(DateTime? lastSeenUtc, DateTime nowUtc) =>
        lastSeenUtc.HasValue && nowUtc - lastSeenUtc.Value < OnlineWindow;

    /// <summary>Đang tưới khi lệnh mới nhất là ON, chưa thất bại hoặc kết thúc, và chưa hết thời lượng.</summary>
    public static bool IsIrrigating(string? action, string? status, DateTime commandSentAtUtc, int durationSec, DateTime nowUtc) =>
        action == "ON"
        && status is not ("FAILED" or "COMPLETED" or "TIMEOUT")
        && commandSentAtUtc.AddSeconds(durationSec) > nowUtc;

    public static int IrrigationRemainingSeconds(DateTime commandSentAtUtc, int durationSec, DateTime nowUtc) =>
        Math.Max(0, (int)(commandSentAtUtc.AddSeconds(durationSec) - nowUtc).TotalSeconds);

    public static string? NormalizeSwitchMode(string? raw)
    {
        var token = raw?.Trim().ToUpperInvariant();
        return token switch
        {
            "AUTO" or "TỰ ĐỘNG" => "AUTO",
            "MANUAL" or "THỦ CÔNG" => "MANUAL",
            "OFF" or "TẮT" => "OFF",
            _ => null
        };
    }

    public static string? NormalizeRelayStatus(string? raw)
    {
        var token = raw?.Trim().ToUpperInvariant();
        return token switch
        {
            "ON" or "BẬT" or "ĐANG TƯỚI" or "1" or "TRUE" => "ON",
            "OFF" or "TẮT" or "0" or "FALSE" => "OFF",
            _ => null
        };
    }

    /// <summary>Ẩm đất: mặc định 60–75 % tối ưu; 50–60 % hoặc 75–85 % cần chú ý; ngoài khoảng đó là nguy cấp.</summary>
    public static string SoilLevel(double? value) => SoilLevel(value, MonitoringClimateLimits.Default);

    /// <summary>Đánh giá độ ẩm đất theo ngưỡng riêng của lô / quy tắc tưới đang áp dụng (hoặc mặc định 60–75 %).</summary>
    public static string SoilLevel(double? value, MonitoringClimateLimits limits)
    {
        if (value is not double soil) return MonitoringLevels.NoData;
        if (soil < limits.SoilCriticalLow || soil > limits.SoilCriticalHigh) return MonitoringLevels.Critical;
        if (soil < limits.SoilOptimalLow || soil > limits.SoilOptimalHigh) return MonitoringLevels.Warning;
        return MonitoringLevels.Ok;
    }

    public static MonitoringClimateLimits WithSoilBand(MonitoringClimateLimits limits, double dryThreshold, double wetThreshold) =>
        wetThreshold > dryThreshold
            ? limits with
            {
                SoilOptimalLow = dryThreshold,
                SoilOptimalHigh = wetThreshold,
                SoilCriticalLow = Math.Max(0, dryThreshold - 10),
                SoilCriticalHigh = Math.Min(100, wetThreshold + 10)
            }
            : limits;

    public static string TemperatureLevel(double? value, MonitoringClimateLimits limits)
    {
        if (value is not double temperature) return MonitoringLevels.NoData;
        if (temperature >= limits.TemperatureHighCritical || temperature <= limits.TemperatureLowCritical) return MonitoringLevels.Critical;
        if (temperature > limits.TemperatureHighWarning || temperature < limits.TemperatureLowWarning) return MonitoringLevels.Warning;
        return MonitoringLevels.Ok;
    }

    public static string HumidityLevel(double? value, MonitoringClimateLimits limits)
    {
        if (value is not double humidity) return MonitoringLevels.NoData;
        if (humidity < limits.HumidityLowCritical) return MonitoringLevels.Critical;
        if (humidity < limits.HumidityLowWarning) return MonitoringLevels.Warning;
        return MonitoringLevels.Ok;
    }

    /// <summary>
    /// Mức của một thiết bị và nhãn vấn đề chính hiển thị ở cột "Cảnh báo".
    /// Mất kết nối hoặc chưa có dữ liệu luôn được xếp vào "Cần chú ý".
    /// Đánh giá độ ẩm đất ưu tiên theo <paramref name="limits"/> của lô/quy tắc tưới, fallback về 60–75 % nếu chưa có cấu hình riêng.
    /// </summary>
    public static (string Level, string? Issue, string IssueLevel) EvaluateDevice(
        DateTime? lastSeenUtc, bool isOnline, string soilLevel, double? soil, string temperatureLevel, double? temperature,
        MonitoringClimateLimits limits, string humidityLevel, int openAlerts, int openCriticalAlerts, string? topAlertLabel)
    {
        if (!lastSeenUtc.HasValue) return (MonitoringLevels.NoData, "Chưa có dữ liệu", MonitoringLevels.NoData);
        if (!isOnline) return (MonitoringLevels.Critical, "Mất kết nối", MonitoringLevels.Critical);

        var resolvedSoilLevel = soil.HasValue ? SoilLevel(soil, limits) : soilLevel;
        var issues = new List<(string Label, string Level)>();
        if (resolvedSoilLevel is MonitoringLevels.Warning or MonitoringLevels.Critical)
            issues.Add((soil < limits.SoilOptimalLow ? (resolvedSoilLevel == MonitoringLevels.Critical ? "Đất khô" : "Gần ngưỡng khô") : "Đất quá ẩm", resolvedSoilLevel));
        if (temperatureLevel is MonitoringLevels.Warning or MonitoringLevels.Critical)
            issues.Add((temperature > limits.TemperatureHighWarning ? "Nhiệt cao" : "Nhiệt thấp", temperatureLevel));
        if (humidityLevel is MonitoringLevels.Warning or MonitoringLevels.Critical)
            issues.Add(("Ẩm không khí thấp", humidityLevel));
        if (openAlerts > 0 && topAlertLabel != null)
            issues.Add((topAlertLabel, openCriticalAlerts > 0 ? MonitoringLevels.Critical : MonitoringLevels.Warning));

        if (issues.Count == 0) return (MonitoringLevels.Ok, null, MonitoringLevels.Ok);
        var top = issues.OrderBy(issue => MonitoringLevels.Rank(issue.Level)).First();
        return (top.Level, top.Label, top.Level);
    }

    /// <summary>Thiết bị thuộc mục "Cần chú ý" khi không ở trạng thái bình thường.</summary>
    public static bool NeedsAttention(string deviceLevel) => deviceLevel != MonitoringLevels.Ok;

    /// <summary>Lô cần chú ý khi có bệnh đang điều trị, đang khóa tưới, hoặc có thiết bị cần chú ý; lô chưa gắn thiết bị trả về NoData.</summary>
    public static string ParcelLevel(IEnumerable<string> deviceLevels, bool hasDisease, bool isHeld)
    {
        var levels = deviceLevels.ToList();
        if (hasDisease) levels.Add(MonitoringLevels.Critical);
        if (isHeld) levels.Add(MonitoringLevels.Warning);
        return levels.Count == 0 ? MonitoringLevels.NoData : MonitoringLevels.Worst(levels.ToArray());
    }

    /// <summary>Hầu hết nút phần cứng IGMS (bao gồm SensorNode / ESP32 có board relay) đều điều khiển được bơm/van; chỉ Gateway không có van tưới.</summary>
    public static bool HasValve(string? deviceType) => !string.Equals(deviceType, "Gateway", StringComparison.OrdinalIgnoreCase);

    public static string DeviceTypeLabel(string? deviceType) => deviceType switch
    {
        "SensorNode" => "Trạm cảm biến",
        "ActuatorNode" => "Bộ điều khiển van",
        _ => "Cảm biến + van tưới"
    };

    public static string AlertTypeLabel(string? alertType) => alertType switch
    {
        "DeviceOffline" => "Mất kết nối",
        "SoilMoistureLow" => "Đất khô",
        "SoilMoistureHigh" => "Đất quá ẩm",
        "AirTemperatureLow" => "Nhiệt thấp",
        "AirTemperatureHigh" => "Nhiệt cao",
        "AirHumidityLow" => "Ẩm không khí thấp",
        "AirHumidityHigh" => "Ẩm không khí cao",
        "LightLow" => "Thiếu sáng",
        "LightHigh" => "Thừa sáng",
        "BatteryLow" => "Pin yếu",
        "RssiWeak" => "Sóng yếu",
        _ => "Có cảnh báo"
    };
}

public sealed record MonitoringDeviceDto(
    int Id,
    string DeviceCode,
    string DeviceTypeLabel,
    bool HasValve,
    DateTime? LastSeenAtUtc,
    bool IsOnline,
    double? SoilMoisture,
    double? AirTemperature,
    double? AirHumidity,
    string SoilLevel,
    string TemperatureLevel,
    string HumidityLevel,
    int OpenAlertCount,
    IReadOnlyList<long> OpenAlertIds,
    string? Issue,
    string IssueLevel,
    bool IsIrrigating,
    int IrrigationRemainingSec,
    string Level,
    string PumpStatus = "UNKNOWN",
    string? SwitchMode = null);

public sealed record MonitoringParcelDto(
    int? ParcelId,
    string ParcelName,
    int GardenId,
    string GardenName,
    string CultivationStatus,
    IReadOnlyList<string> Diseases,
    IReadOnlyList<string> HoldReasons,
    string Level,
    IReadOnlyList<MonitoringDeviceDto> Devices);

public sealed record MonitoringGardenDto(int Id, string Name);

public sealed record MonitoringTotalsDto(
    int GardenCount,
    int ParcelCount,
    int DeviceCount,
    int OnlineCount,
    int OfflineCount,
    int IrrigatingCount,
    int AttentionDeviceCount,
    int NormalDeviceCount,
    int ParcelsOutOfRange,
    int ParcelsCritical,
    int DryParcels,
    int HotParcels,
    int HumidityParcels,
    int OpenAlertCount,
    int CriticalOpenAlertCount,
    int DiseasedParcelCount,
    int HeldParcelCount);

public sealed record ManagerMonitoringDto(
    DateTime GeneratedAtUtc,
    IReadOnlyList<MonitoringGardenDto> Gardens,
    MonitoringTotalsDto Totals,
    IReadOnlyList<MonitoringParcelDto> Parcels);

/// <summary>Một dòng trong "Cảnh báo &amp; bệnh hại mới nhất": cảnh báo thiết bị (Kind = alert) hoặc ca bệnh trong sổ (Kind = disease).</summary>
public sealed record MonitoringIncidentDto(
    string Kind,
    long Id,
    string Type,
    string Title,
    string Severity,
    string SeverityLabel,
    string Message,
    string? DeviceCode,
    int GardenId,
    string GardenName,
    int? ParcelId,
    string? ParcelName,
    bool IsHandled,
    DateTime OccurredAtUtc,
    DateTime? HandledAtUtc);

public sealed record MonitoringIncidentPageDto(
    IReadOnlyList<MonitoringIncidentDto> Items,
    int OpenCount,
    int DiseaseCount,
    int AllCount,
    int TotalForFilter);
