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

    public bool IsEnabled { get; set; } = true;
    public DateTime? LastTriggered { get; set; }

    // Thông số phần cứng thực tế & Đồng bộ từ xa qua MQTT xuống ESP32
    public int? TargetDeviceId { get; set; } = 1;
    public string TargetDeviceCode { get; set; } = "ESP32_ZONE_A_01";
    public double DryThreshold { get; set; } = 50.0;     // Độ ẩm đất < ngưỡng này -> Tự động bật van
    public double WetThreshold { get; set; } = 75.0;     // Độ ẩm đất >= ngưỡng này -> Tự động ngắt van
    public int PumpDurationSeconds { get; set; } = 15;   // Thời gian tưới mỗi lần (giây)
    public int CooldownSeconds { get; set; } = 60;       // Thời gian hồi ngấm nước (giây)
    public DateTime? LastSyncedAt { get; set; }          // Thời điểm đồng bộ qua MQTT
    public bool IsSynced { get; set; } = true;           // Đã đồng bộ thành công
}

/// <summary>
/// Summary report model for the farm manager.
/// </summary>
public class FarmManagerReportViewModel
{
    public string GardenName { get; set; } = "Vườn Đỉnh Tu Mơ Rông";
    public int GardenCount { get; set; }
    public int ParcelCount { get; set; }
    public int NodeCount { get; set; }
    public int ActiveRuleCount { get; set; }
    public double AvgSoilMoisture { get; set; }
    public double AvgAirTemp { get; set; }
    public double AvgAirHumidity { get; set; }
    public double ComplianceScore { get; set; } = 98.4;
    public int TotalTelemetryPoints { get; set; }
    public List<AlertLog> Alerts { get; set; } = new();
    public List<IrrigationCommandLog> RecentCommands { get; set; } = new();
}
