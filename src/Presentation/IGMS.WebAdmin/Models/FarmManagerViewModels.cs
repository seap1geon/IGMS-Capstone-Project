using System;
using System.Collections.Generic;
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
