using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using IGMS.Domain.Entities;

namespace IGMS.WebAdmin.Models;

/// <summary>
/// Detailed telemetry and hardware information for an IoT Node.
/// </summary>
public class DeviceNodeViewModel
{
    public int Id { get; set; }
    public int GardenId { get; set; }
    public string GardenName { get; set; } = string.Empty;
    public int? ParcelId { get; set; }
    public string? ParcelName { get; set; }
    public string DeviceCode { get; set; } = string.Empty;
    public string DeviceType { get; set; } = "SensorNode";
    public string Status { get; set; } = "Active";
    public DateTime? InstallDate { get; set; }
    public string FirmwareVersion { get; set; } = "v1.2.4-esp32";
    public string? Description { get; set; }

    // Applied Irrigation Rule Template
    public int? AppliedRuleId { get; set; }
    public string? AppliedRuleName { get; set; }

    // Telemetry state for dynamic DOM IDs
    public double? LastSoilMoisture { get; set; }
    public double? LastTemp { get; set; }
    public double? LastHumidity { get; set; }
    public double? LastLightLux { get; set; }
    public int? BatteryPct { get; set; }
    public int? RssiDbm { get; set; }
    public DateTime? LastSeen { get; set; }
    public string DataSource { get; set; } = "Unknown";
    public bool IsOnline { get; set; } = true;
    public string SwitchMode { get; set; } = "AUTO";
    public string LightStatus { get; set; } = "OFF";
    public string PumpStatus { get; set; } = "OFF";
    public string? HardwarePumpStatus { get; set; }
    public DateTime? HardwareStateUpdatedAt { get; set; }
    public double LightThresholdLow { get; set; } = 200.0;
    public double LightThresholdHigh { get; set; } = 500.0;
    public bool IsAutoLightEnabled { get; set; } = true;
    public List<DeviceTelemetryPointViewModel> RecentReadings { get; set; } = new();
}

public class DeviceTelemetryPointViewModel
{
    public DateTime Timestamp { get; set; }
    public double SoilMoisture { get; set; }
    public double AirTemp { get; set; }
    public double AirHumidity { get; set; }
    public double LightLux { get; set; }
    public int BatteryPct { get; set; }
    public int RssiDbm { get; set; }
    public string DataSource { get; set; } = "Unknown";
}

/// <summary>
/// Actuator Type Option for reusable rule templates.
/// </summary>
public class ActuatorTypeOptionViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int DefaultRelayId { get; set; }
}

/// <summary>
/// Configuration rule for threshold-based automatic irrigation (Rule Template).
/// </summary>
public class AutoIrrigationRuleViewModel
{
    public int Id { get; set; }
    public int GardenId { get; set; }
    public string GardenName { get; set; } = string.Empty;
    public string RuleName { get; set; } = string.Empty;
    public string ConditionDisplay { get; set; } = string.Empty;
    public string SensorMetric { get; set; } = "SoilMoisture";
    public double ThresholdValue { get; set; } = 65.0;
    public string Operator { get; set; } = "<";
    
    // Generic Actuator Type / Relay Category
    public int ActuatorTypeId { get; set; } = 1;
    public string TargetActuatorTypeName { get; set; } = "Relay 1 - Van Phun Sương Vi Hạt Áp Lực";
    public string TargetActuator { get; set; } = string.Empty;
    public int RelayId { get; set; } = 1;
    public int DurationMinutes { get; set; } = 15;
    public string ScheduleType { get; set; } = "Tự Động 24/7 (AI Guard)";
    
    // Multiple Parcels or Devices applied to this rule
    public List<int> AppliedParcelIds { get; set; } = new();
    public List<string> AppliedParcelNames { get; set; } = new();
    public List<int> TargetDeviceIds { get; set; } = new();
    public List<string> TargetDeviceCodes { get; set; } = new();
    public List<IrrigationRuleDeviceTargetViewModel> AppliedDevices { get; set; } = new();

    public bool IsEnabled { get; set; }
    public DateTime? LastTriggered { get; set; }

    // Thông số phần cứng thực tế & Đồng bộ từ xa qua MQTT xuống ESP32
    public int? TargetDeviceId { get; set; }
    public string TargetDeviceCode { get; set; } = string.Empty;
    public double DryThreshold { get; set; } = 50.0;     // Độ ẩm đất < ngưỡng này -> Tự động bật van
    public double WetThreshold { get; set; } = 75.0;     // Độ ẩm đất >= ngưỡng này -> Tự động ngắt van
    public int PumpDurationSeconds { get; set; } = 15;   // Thời gian tưới mỗi lần (giây)
    public int CooldownSeconds { get; set; } = 60;       // Thời gian hồi ngấm nước (giây)

    // Cấu hình tự động hóa chiếu sáng đèn LED quang hợp (Relay Kênh 3 - GPIO 25)
    public double LightThresholdLow { get; set; } = 200.0;   // Ánh sáng (Lux) < ngưỡng này -> Tự động bật đèn bù sáng
    public double LightThresholdHigh { get; set; } = 500.0;  // Ánh sáng (Lux) >= ngưỡng này -> Tự động tắt đèn
    public bool IsAutoLightEnabled { get; set; } = true;     // Kích hoạt tự động hóa đèn theo cảm biến ánh sáng

    public DateTime? LastSyncedAt { get; set; }          // Thời điểm đồng bộ qua MQTT
    public bool IsSynced { get; set; }                   // Đã đồng bộ thành công
}

/// <summary>Device and location labels used to summarize a rule's targets.</summary>
public class IrrigationRuleDeviceTargetViewModel
{
    public int DeviceId { get; set; }
    public string DeviceCode { get; set; } = string.Empty;
    public string DeviceType { get; set; } = string.Empty;
    public int GardenId { get; set; }
    public string GardenName { get; set; } = string.Empty;
    public int? ParcelId { get; set; }
    public string? ParcelName { get; set; }
}

/// <summary>
/// Summary report model for the farm manager.
/// </summary>
public class FarmManagerReportViewModel
{
    public IReadOnlyList<ReportGardenOption> Gardens { get; init; } = Array.Empty<ReportGardenOption>();
    public int? SelectedGardenId { get; init; }
    public int Days { get; init; }
    public DateTime LocalStart { get; init; }
    public DateTime LocalEnd { get; init; }
    public long TotalTelemetryPoints { get; init; }
    public double? AvgSoilMoisture { get; init; }
    public double? AvgAirTemp { get; init; }
    public double? AvgAirHumidity { get; init; }
    public IReadOnlyList<DailyFarmReading> DailyReadings { get; init; } = Array.Empty<DailyFarmReading>();
    public int AlertCount { get; init; }
    public int AcknowledgedAlertCount { get; init; }
    public int CommandCount { get; init; }
    public IReadOnlyList<AlertLog> Alerts { get; init; } = Array.Empty<AlertLog>();
    public IReadOnlyList<IrrigationCommandLog> RecentCommands { get; init; } = Array.Empty<IrrigationCommandLog>();
}

public sealed record ReportGardenOption(int Id, string Name);

public sealed record DailyFarmReading(DateTime Date, long Count, double? SoilMoisture, double? AirTemp, double? AirHumidity);

public sealed record KpiBadge(string Label, string Tone);

public sealed record AlertSeverityBadge(string Label, string Tone);

public sealed record CommandStatusBadge(string Label, string Tone, string Icon);

/// <summary>Vietnamese localization and Ngoc Linh threshold evaluation helpers for FarmManager reports.</summary>
public static partial class FarmManagerReportLocalization
{
    private static readonly IReadOnlyDictionary<string, string> AlertTypeLabels =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["DeviceOffline"] = "Mất kết nối thiết bị",
            ["HighTemperature"] = "Nhiệt độ vượt ngưỡng",
            ["AirTemperatureHigh"] = "Nhiệt độ vượt ngưỡng",
            ["LowTemperature"] = "Nhiệt độ xuống thấp",
            ["AirTemperatureLow"] = "Nhiệt độ xuống thấp",
            ["LowSoilMoisture"] = "Độ ẩm đất thấp",
            ["SoilMoistureLow"] = "Độ ẩm đất thấp",
            ["HighSoilMoisture"] = "Độ ẩm đất quá cao",
            ["SoilMoistureHigh"] = "Độ ẩm đất quá cao",
            ["LowHumidity"] = "Độ ẩm không khí thấp",
            ["AirHumidityLow"] = "Độ ẩm không khí thấp",
            ["HighHumidity"] = "Độ ẩm không khí quá cao",
            ["AirHumidityHigh"] = "Độ ẩm không khí quá cao",
            ["LightLow"] = "Cường độ ánh sáng thấp",
            ["LightHigh"] = "Cường độ ánh sáng vượt ngưỡng",
            ["BatteryLow"] = "Pin thiết bị yếu",
            ["RssiWeak"] = "Tín hiệu sóng yếu"
        };

    public static string AlertTypeLabel(string? alertType) =>
        !string.IsNullOrWhiteSpace(alertType) && AlertTypeLabels.TryGetValue(alertType.Trim(), out var label)
            ? label
            : string.IsNullOrWhiteSpace(alertType) ? "Cảnh báo hệ thống" : alertType;

    public static string FormatAlertMessage(string? rawMessage)
    {
        if (string.IsNullOrWhiteSpace(rawMessage)) return "—";

        var text = DeviceOfflineEnRegex().Replace(rawMessage, match =>
            $"Thiết bị ngừng gửi dữ liệu quá {match.Groups[1].Value} phút.");

        text = LastReadingEnRegex().Replace(text, match =>
        {
            var token = match.Groups[1].Value.Trim().TrimEnd('.');
            if (!DateTime.TryParse(token, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var utcTime))
                return string.Empty;

            return $"Ghi nhận cuối: {utcTime.AddHours(7):HH:mm · dd/MM/yyyy}.";
        });

        text = text
            .Replace("Soil moisture is below the irrigation threshold:", "Độ ẩm đất thấp hơn ngưỡng tưới:", StringComparison.OrdinalIgnoreCase)
            .Replace("Soil moisture is above the safe range:", "Độ ẩm đất vượt ngưỡng an toàn:", StringComparison.OrdinalIgnoreCase)
            .Replace("Air temperature is above the safe range:", "Nhiệt độ không khí cao hơn ngưỡng an toàn:", StringComparison.OrdinalIgnoreCase)
            .Replace("Air temperature is below the safe range:", "Nhiệt độ không khí thấp hơn ngưỡng an toàn:", StringComparison.OrdinalIgnoreCase)
            .Replace("Relative humidity is below the safe range:", "Độ ẩm không khí thấp hơn ngưỡng an toàn:", StringComparison.OrdinalIgnoreCase)
            .Replace("Relative humidity is above the safe range:", "Độ ẩm không khí cao hơn ngưỡng an toàn:", StringComparison.OrdinalIgnoreCase)
            .Replace("Canopy light is below the safe range:", "Cường độ ánh sáng thấp hơn ngưỡng an toàn:", StringComparison.OrdinalIgnoreCase)
            .Replace("Canopy light is above the safe range:", "Cường độ ánh sáng cao hơn ngưỡng an toàn:", StringComparison.OrdinalIgnoreCase)
            .Replace("Device battery is low:", "Pin thiết bị thấp:", StringComparison.OrdinalIgnoreCase)
            .Replace("Device radio signal is weak:", "Tín hiệu sóng vô tuyến yếu:", StringComparison.OrdinalIgnoreCase)
            .Replace("Warning threshold:", "Ngưỡng cảnh báo:", StringComparison.OrdinalIgnoreCase)
            .Replace("critical threshold:", "ngưỡng nghiêm trọng:", StringComparison.OrdinalIgnoreCase);

        return MultiSpaceRegex().Replace(text, " ").Trim();
    }

    public static AlertSeverityBadge SeverityDisplay(string? severity) =>
        (severity ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "critical" or "danger" or "high" => new("Nghiêm trọng", "critical"),
            "warning" or "medium" => new("Cảnh báo", "warning"),
            _ => new("Thông tin", "info")
        };

    public static CommandStatusBadge CommandStatusDisplay(string? status) =>
        (status ?? string.Empty).Trim().ToUpperInvariant() switch
        {
            "COMPLETED" => new("Hoàn thành", "completed", "bi-check-lg"),
            "ACKNOWLEDGED" or "SUCCESS" => new("Đã tiếp nhận", "ack", "bi-check2-circle"),
            "PENDING" or "SENT" => new("Đang chờ", "pending", "bi-hourglass-split"),
            "FAILED" => new("Thất bại", "failed", "bi-x-circle-fill"),
            "TIMEOUT" => new("Quá thời gian", "failed", "bi-clock-history"),
            "DELIVERYUNKNOWN" => new("Chưa rõ trạng thái", "pending", "bi-question-circle"),
            _ => new(string.IsNullOrWhiteSpace(status) ? "—" : status, "neutral", "bi-dash-circle")
        };

    public static KpiBadge TelemetryCountBadge(long count) =>
        count > 0 ? new("Đang ghi nhận", "good") : new("Chưa có dữ liệu", "neutral");

    public static KpiBadge SoilMoistureBadge(double? value) => value switch
    {
        null => new("Chưa có dữ liệu", "neutral"),
        < 50 => new("Khô hạn", "danger"),
        < 55 => new("Hơi khô", "warning"),
        <= 75 => new("Ổn định", "good"),
        _ => new("Quá ẩm", "warning")
    };

    public static KpiBadge AirTemperatureBadge(double? value) => value switch
    {
        null => new("Chưa có dữ liệu", "neutral"),
        < 10 => new("Rét hại", "danger"),
        < 15 => new("Hơi lạnh", "warning"),
        <= 25 => new("Mát dịu", "good"),
        <= 28 => new("Hơi cao", "warning"),
        _ => new("Nắng nóng", "danger")
    };

    public static KpiBadge AirHumidityBadge(double? value) => value switch
    {
        null => new("Chưa có dữ liệu", "neutral"),
        < 65 => new("Khô hanh", "danger"),
        < 70 => new("Hơi thấp", "warning"),
        <= 90 => new("Ổn định", "good"),
        _ => new("Ẩm cao", "info")
    };

    [GeneratedRegex(@"Device\s+has\s+not\s+sent\s+(?:any\s+)?telemetry\s+for\s+more\s+than\s+(\d+)\s+minutes\.?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DeviceOfflineEnRegex();

    [GeneratedRegex(@"Last\s+reading:\s*([0-9T:\-\.+Z]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LastReadingEnRegex();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex MultiSpaceRegex();
}
