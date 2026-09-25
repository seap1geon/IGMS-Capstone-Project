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
    public string DeviceCode { get; set; } = string.Empty;
    public string DeviceType { get; set; } = "SensorNode";
    public string Status { get; set; } = "Active";
    public DateTime? InstallDate { get; set; }
    public string FirmwareVersion { get; set; } = "v1.2.4-esp32";
    public string? Description { get; set; }

    // Telemetry state for dynamic DOM IDs
    public double LastSoilMoisture { get; set; }
    public double LastTemp { get; set; }
    public double LastHumidity { get; set; }
    public double LastLightLux { get; set; }
    public int BatteryPct { get; set; } = 95;
    public int RssiDbm { get; set; } = -68;
    public DateTime? LastSeen { get; set; }
    public bool IsOnline { get; set; } = true;
}

/// <summary>
/// Configuration rule for threshold-based automatic irrigation.
/// </summary>
public class AutoIrrigationRuleViewModel
{
    public int Id { get; set; }
    public int GardenId { get; set; }
    public string GardenName { get; set; } = string.Empty;
    public string ParcelName { get; set; } = string.Empty;
    public string RuleName { get; set; } = string.Empty;
    public string ConditionDisplay { get; set; } = string.Empty;
    public string SensorMetric { get; set; } = "SoilMoisture";
    public double ThresholdValue { get; set; }
    public string Operator { get; set; } = "<";
    public string TargetActuator { get; set; } = string.Empty;
    public int RelayId { get; set; } = 1;
    public int DurationMinutes { get; set; } = 15;
    public string ScheduleType { get; set; } = "Tự Động 24/7 (AI Guard)";
    public bool IsEnabled { get; set; } = true;
    public DateTime? LastTriggered { get; set; }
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
