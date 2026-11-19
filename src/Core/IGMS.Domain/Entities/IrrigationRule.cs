using IGMS.Domain.Common;

namespace IGMS.Domain.Entities;

/// <summary>
/// Reusable irrigation configuration owned by a farm manager. A rule may exist
/// without assigned devices; devices reference at most one rule through Device.
/// </summary>
public class IrrigationRule : BaseEntity
{
    public int Id { get; set; }
    public string OwnerUserId { get; set; } = string.Empty;
    public string RuleName { get; set; } = string.Empty;
    public string SensorMetric { get; set; } = "SoilMoisture";
    public string Operator { get; set; } = "<";
    public double ThresholdValue { get; set; } = 50;
    public int ActuatorTypeId { get; set; } = 1;
    public string TargetActuatorTypeName { get; set; } = string.Empty;
    public string TargetActuator { get; set; } = string.Empty;
    public int RelayId { get; set; } = 1;
    public string ScheduleType { get; set; } = "Tự Động 24/7 (AI Guard)";
    public double DryThreshold { get; set; } = 50;
    public double WetThreshold { get; set; } = 75;
    public int PumpDurationSeconds { get; set; } = 15;
    public int CooldownSeconds { get; set; } = 60;
    public bool IsEnabled { get; set; }
    public bool IsSynced { get; set; }
    public DateTime? LastSyncedAt { get; set; }
    public DateTime? LastTriggered { get; set; }
    /// <summary>Giai đoạn sinh trưởng sâm Ngọc Linh của quy tắc mẫu; null là quy tắc tùy chỉnh.</summary>
    public string? GrowthStage { get; set; }

    public ICollection<Device> Devices { get; set; } = new List<Device>();
}
