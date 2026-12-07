using System.Text.Json.Serialization;

namespace IGMS.MobileApp.Models;

// Dữ liệu của vai trò FarmManager, khớp với hợp đồng JSON của IGMS.WebApi.

#region Tưới: api/manager/irrigation

public sealed class IrrigationOverviewModel
{
    public DateTime GeneratedAtUtc { get; set; }
    public string CurrentStage { get; set; } = string.Empty;
    public string CurrentStageName { get; set; } = string.Empty;
    public string SeasonLabel { get; set; } = string.Empty;
    public bool HasTemplates { get; set; }
    public bool CanStartManual { get; set; }
    public int MaxManualDurationSeconds { get; set; } = 120;
    public List<GrowthStageModel> Stages { get; set; } = [];
    public List<IrrigationRuleItem> Rules { get; set; } = [];
    public List<IrrigationDeviceItem> Devices { get; set; } = [];
    public List<GuardSettingModel> Guards { get; set; } = [];
    public List<IrrigationHoldItem> Holds { get; set; } = [];
    public List<CodeOption> Diseases { get; set; } = [];
    public List<CodeOption> Severities { get; set; } = [];
}

public sealed class GrowthStageModel
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string MonthsLabel { get; set; } = string.Empty;
    public double DryThreshold { get; set; }
    public double WetThreshold { get; set; }
    public int PumpDurationSeconds { get; set; }
    public int CooldownSeconds { get; set; }
    public string Note { get; set; } = string.Empty;
}

public sealed class IrrigationRuleItem
{
    public int Id { get; set; }
    public string RuleName { get; set; } = string.Empty;
    public string? GrowthStage { get; set; }
    public string? GrowthStageName { get; set; }
    public string? StageMonths { get; set; }
    public double DryThreshold { get; set; }
    public double WetThreshold { get; set; }
    public int PumpDurationSeconds { get; set; }
    public int CooldownSeconds { get; set; }
    public string ScheduleType { get; set; } = string.Empty;
    public bool IsEnabled { get; set; }
    public bool IsSynced { get; set; }
    public DateTime? LastSyncedAt { get; set; }
    public DateTime? LastTriggered { get; set; }
    public List<RuleDeviceItem> Devices { get; set; } = [];

    public bool IsStageRule => !string.IsNullOrEmpty(GrowthStage);
}

public sealed class RuleDeviceItem
{
    public int DeviceId { get; set; }
    public string DeviceCode { get; set; } = string.Empty;
    public int GardenId { get; set; }
    public string GardenName { get; set; } = string.Empty;
    public int? ParcelId { get; set; }
    public string? ParcelName { get; set; }
}

public sealed class IrrigationDeviceItem
{
    public int DeviceId { get; set; }
    public string DeviceCode { get; set; } = string.Empty;
    public string? DeviceType { get; set; }
    public string Status { get; set; } = string.Empty;
    public int GardenId { get; set; }
    public string GardenName { get; set; } = string.Empty;
    public int? ParcelId { get; set; }
    public string? ParcelName { get; set; }
    public string ParcelType { get; set; } = "Main";
    public DateTime? PlantedOn { get; set; }
    public int? RuleId { get; set; }
    public string? RuleName { get; set; }
    public bool RuleEnabled { get; set; }
    public bool IsAuto { get; set; }
    public string SwitchMode { get; set; } = "AUTO";
    public string PumpStatus { get; set; } = "OFF";
    public string LightStatus { get; set; } = "OFF";
    public double LightThresholdLow { get; set; } = 200;
    public double LightThresholdHigh { get; set; } = 500;
    public bool IsAutoLightEnabled { get; set; } = true;
    public string Stage { get; set; } = string.Empty;
    public string StageName { get; set; } = string.Empty;
    public bool CanUseRule { get; set; }
    public bool CanIrrigate { get; set; }
    public List<string> Diseases { get; set; } = [];
    public List<IrrigationHoldItem> Holds { get; set; } = [];

    public string LocationText => string.IsNullOrWhiteSpace(ParcelName) ? $"{GardenName} · chưa gắn lô" : $"{GardenName} · {ParcelName}";
}

public sealed class IrrigationHoldItem
{
    public long Id { get; set; }
    public int DeviceId { get; set; }
    public string DeviceCode { get; set; } = string.Empty;
    public int GardenId { get; set; }
    public string GardenName { get; set; } = string.Empty;
    public int? ParcelId { get; set; }
    public string? ParcelName { get; set; }
    public string GuardType { get; set; } = string.Empty;
    public string GuardLabel { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public DateTime StartedAtUtc { get; set; }
    public string ReleaseText { get; set; } = string.Empty;
    public string SuggestedAction { get; set; } = string.Empty;
}

public sealed class GuardSettingModel
{
    public string GuardType { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public bool IsEnabled { get; set; }
    public double TriggerValue { get; set; }
    public double? SecondaryValue { get; set; }
    public double ReleaseValue { get; set; }
    public int SustainMinutes { get; set; }
    public int? StartHour { get; set; }
    public int? EndHour { get; set; }
    public string ReleaseText { get; set; } = string.Empty;
    public string SuggestedAction { get; set; } = string.Empty;
}

public sealed class CodeOption
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool Flag { get; set; }
}

public sealed class IrrigationCommandItem
{
    public string CommandId { get; set; } = string.Empty;
    public string DeviceId { get; set; } = string.Empty;
    public int GardenId { get; set; }
    public string GardenName { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public int DurationSec { get; set; }
    public string Status { get; set; } = string.Empty;
    public string CommandSource { get; set; } = string.Empty;
    public DateTime SentAtUtc { get; set; }
    public DateTime? ExecutedAtUtc { get; set; }
    public string? FailureReason { get; set; }
}

/// <summary>Trạng thái một lệnh tưới (api/Irrigation/commands/{id} và kết quả gửi lệnh).</summary>
public sealed class IrrigationCommandStatus
{
    public string CommandId { get; set; } = string.Empty;
    public int GardenId { get; set; }
    public string DeviceId { get; set; } = string.Empty;
    public int RelayId { get; set; }
    public string Action { get; set; } = string.Empty;
    public int DurationSec { get; set; }
    public string Status { get; set; } = string.Empty;
    public string StatusLabel { get; set; } = string.Empty;
    public DateTime SentAt { get; set; }
    public DateTime? AcknowledgedAt { get; set; }
    public string? FailureReason { get; set; }
    public bool CompletionConfirmed { get; set; }

    public bool IsFinal => !string.Equals(Status, "Pending", StringComparison.OrdinalIgnoreCase)
        && !string.Equals(Status, "DeliveryUnknown", StringComparison.OrdinalIgnoreCase);
}

public sealed class IrrigationCommandReply
{
    public string? CommandId { get; set; }
    public string? Status { get; set; }
    public string? Message { get; set; }
    public IrrigationCommandStatus? Command { get; set; }
}

public sealed class DiseaseRecordItem
{
    public long Id { get; set; }
    public int ParcelId { get; set; }
    public string DiseaseCode { get; set; } = string.Empty;
    public string DiseaseName { get; set; } = string.Empty;
    public bool AffectsRoot { get; set; }
    public DateTime DetectedOn { get; set; }
    public int? AffectedPlants { get; set; }
    public string Severity { get; set; } = string.Empty;
    public string SeverityName { get; set; } = string.Empty;
    public string? Measures { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTime? ResolvedAtUtc { get; set; }
    public string? ResolutionNote { get; set; }

    public bool IsTreating => Status == "Treating";
}

public sealed class RuleUpsertRequest
{
    public string RuleName { get; set; } = string.Empty;
    public double DryThreshold { get; set; }
    public double WetThreshold { get; set; }
    public int PumpDurationSeconds { get; set; }
    public int CooldownSeconds { get; set; }
    public string? ScheduleType { get; set; }
    public List<int> DeviceIds { get; set; } = [];
    public bool ConfirmReassignment { get; set; }
}

public sealed class StageRuleRequest
{
    public double DryThreshold { get; set; }
    public double WetThreshold { get; set; }
    public int PumpDurationSeconds { get; set; }
    public int CooldownSeconds { get; set; }
}

public sealed class DeviceModeRequest
{
    public string Mode { get; set; } = "Manual";
    public int? RuleId { get; set; }
    public string? ParcelType { get; set; }
    public DateTime? PlantedOn { get; set; }
}

public sealed class GuardSettingsRequest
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

public sealed class DiseaseRequest
{
    public string DiseaseCode { get; set; } = string.Empty;
    public DateTime DetectedOn { get; set; }
    public int? AffectedPlants { get; set; }
    public string Severity { get; set; } = "Medium";
    public string? Measures { get; set; }
}

#endregion

#region Báo cáo và cảnh báo: api/manager

public sealed class ParcelClimateProfileModel
{
    public int Id { get; set; }
    public int ParcelId { get; set; }
    public string GrowthStage { get; set; } = string.Empty;
    public string SourceUrl { get; set; } = string.Empty;
    public string RecordedByUserId { get; set; } = string.Empty;
    public bool Approved { get; set; }
    public DateTime EffectiveAt { get; set; }
    public double HighTemperatureC { get; set; }
    public double CriticalTemperatureC { get; set; }
    public double LowHumidityRh { get; set; }
    public double CriticalHumidityRh { get; set; }
    public int SustainMinutes { get; set; }
    public int RecoveryMinutes { get; set; }
    public int MaxSampleGapSeconds { get; set; }
}

public sealed class ParcelClimateDailyModel
{
    public DateOnly Date { get; set; }
    public int UtcOffsetHours { get; set; }
    public List<ClimateDailySeriesModel> Series { get; set; } = [];
}

public sealed class ClimateDailySeriesModel
{
    public string DeviceId { get; set; } = string.Empty;
    public int ProfileId { get; set; }
    public int Samples { get; set; }
    public ClimateMetricSummaryModel Temperature { get; set; } = new();
    public ClimateMetricSummaryModel Humidity { get; set; } = new();
    public List<ClimateHourlyPointModel> Hourly { get; set; } = [];
}

public sealed class ClimateMetricSummaryModel
{
    public int ValidSamples { get; set; }
    public float? Min { get; set; }
    public float? Max { get; set; }
    public double? Average { get; set; }
    public double CoveredMinutes { get; set; }
    public double BreachMinutes { get; set; }
}

public sealed class ClimateHourlyPointModel
{
    public int Hour { get; set; }
    public double? Temperature { get; set; }
    public double? Humidity { get; set; }
}

public sealed class ParcelClimateProfileRequestModel
{
    public string GrowthStage { get; set; } = string.Empty;
    public string SourceUrl { get; set; } = string.Empty;
    public bool Approved { get; set; }
    public double HighTemperatureC { get; set; }
    public double CriticalTemperatureC { get; set; }
    public double LowHumidityRh { get; set; }
    public double CriticalHumidityRh { get; set; }
    public int SustainMinutes { get; set; }
    public int RecoveryMinutes { get; set; }
    public int MaxSampleGapSeconds { get; set; }
}

public sealed class ReportScopeModel
{
    public List<ReportGardenOption> Gardens { get; set; } = [];
}

public sealed class ReportGardenOption
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public List<ReportParcelOption> Parcels { get; set; } = [];
}

public sealed class ReportParcelOption
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int DeviceCount { get; set; }
}

public sealed class ReportSummaryModel
{
    public DateTime PeriodStartUtc { get; set; }
    public DateTime PeriodEndUtc { get; set; }
    public string ScopeName { get; set; } = string.Empty;
    public int GardenCount { get; set; }
    public int ParcelCount { get; set; }
    public int DeviceCount { get; set; }
    public int TelemetryCount { get; set; }
    public double? OptimalClimatePercentage { get; set; }
    public double? AverageSoilMoisture { get; set; }
    public double? MinSoilMoisture { get; set; }
    public double? MaxSoilMoisture { get; set; }
    public double? AverageAirTemperature { get; set; }
    public double? MinAirTemperature { get; set; }
    public double? MaxAirTemperature { get; set; }
    public double? AverageAirHumidity { get; set; }
    public double? AverageLightLux { get; set; }
    public double? SensorDataQuality { get; set; }
    public int TotalIrrigationCount { get; set; }
    public double TotalIrrigationMinutes { get; set; }
    public int AutoIrrigationCount { get; set; }
    public int ManualIrrigationCount { get; set; }
    public int AlertCount { get; set; }
    public int AcknowledgedAlertCount { get; set; }
    public int CriticalAlertCount { get; set; }
}

public sealed class ManagerMonitoringTotalsModel
{
    public int ParcelCount { get; set; }
    public int DeviceCount { get; set; }
    public int OnlineCount { get; set; }
    public int OfflineCount { get; set; }
    public int IrrigatingCount { get; set; }
    public int ParcelsOutOfRange { get; set; }
    public int ParcelsCritical { get; set; }
    public int DryParcels { get; set; }
    public int HotParcels { get; set; }
    public int HumidityParcels { get; set; }
    public int OpenAlertCount { get; set; }
    public int CriticalOpenAlertCount { get; set; }
    public int DiseasedParcelCount { get; set; }
    public int HeldParcelCount { get; set; }
}

public sealed class ReportSeriesModel
{
    public string Granularity { get; set; } = string.Empty;
    public List<ReportPointModel> Points { get; set; } = [];
}

public sealed class ReportPointModel
{
    public DateTime Date { get; set; }
    public string Label { get; set; } = string.Empty;
    public double? SoilMoisture { get; set; }
    public double? AirTemperature { get; set; }
    public double? AirHumidity { get; set; }
    public double? LightLux { get; set; }
    public double IrrigationMinutes { get; set; }
    public int Samples { get; set; }
}

public sealed class ParcelAlertPage
{
    public List<ParcelAlertItem> Items { get; set; } = [];
    public int TotalCount { get; set; }
    public int AllCount { get; set; }
    public int OpenCount { get; set; }
    public int AcknowledgedCount { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}

public sealed class ParcelAlertItem
{
    public long Id { get; set; }
    public string? DeviceId { get; set; }
    public string AlertType { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string Severity { get; set; } = string.Empty;
    public bool IsAcknowledged { get; set; }
    public DateTime TriggeredAt { get; set; }
    public DateTime? AcknowledgedAt { get; set; }
    public DateTime? RecoveredAt { get; set; }
    public int? ParcelId { get; set; }
}

public sealed class NotificationPageModel
{
    public List<NotificationItem> Items { get; set; } = [];
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalCount { get; set; }
}

public sealed class NotificationItem
{
    public string Id { get; set; } = string.Empty;
    public int GardenId { get; set; }
    public string GardenName { get; set; } = string.Empty;
    public int? DeviceRecordId { get; set; }
    public string? DeviceCode { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string Severity { get; set; } = string.Empty;
    public DateTime TriggeredAt { get; set; }
    public DateTime? ReadAt { get; set; }
    public bool IsAcknowledged { get; set; }
    public DateTime? AcknowledgedAt { get; set; }
}

public sealed class UnreadCountModel
{
    public int Count { get; set; }
}

#endregion

#region Nhân sự: api/gardens/{id}/staff, api/Parcels

public sealed class GardenStaffModel
{
    public int GardenId { get; set; }
    public string GardenName { get; set; } = string.Empty;
    public string? Location { get; set; }
    public bool CanManageManagers { get; set; }
    public List<GardenManagerItem> Managers { get; set; } = [];
    public List<GardenFarmerItem> Farmers { get; set; } = [];
}

public sealed class GardenManagerItem
{
    public string UserId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public DateTime StartedAt { get; set; }
    public string? AssignedByName { get; set; }
}

public sealed class GardenFarmerItem
{
    public string UserId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public bool PendingActivation { get; set; }
    public List<GardenFarmerParcelItem> Parcels { get; set; } = [];
}

public sealed class GardenFarmerParcelItem
{
    public int ParcelId { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class StaffCandidateItem
{
    public string UserId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public int? CurrentGardenId { get; set; }
    public string? CurrentGardenName { get; set; }
    public bool Available { get; set; }
}

public sealed class ParcelWithAssignment
{
    public int Id { get; set; }
    public int GardenId { get; set; }
    public string GardenName { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string CultivationStatus { get; set; } = string.Empty;
    public ParcelAssignmentItem? FarmerAssignment { get; set; }
}

public sealed class ParcelAssignmentItem
{
    public long Id { get; set; }
    public string FarmerId { get; set; } = string.Empty;
    public string FarmerName { get; set; } = string.Empty;
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public bool IsEffective { get; set; }
}

public sealed class EligibleFarmerItem
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int GardenId { get; set; }
}

#endregion

/// <summary>Số đo mới nhất của api/Telemetry/latest (API trả tên trường dạng snake_case).</summary>
public sealed class LatestTelemetryWire
{
    [JsonPropertyName("device_id")] public string DeviceId { get; set; } = string.Empty;
    [JsonPropertyName("garden_id")] public int GardenId { get; set; }
    [JsonPropertyName("timestamp")] public DateTime Timestamp { get; set; }
    [JsonPropertyName("soil_moisture")] public double SoilMoisture { get; set; }
    [JsonPropertyName("air_temp")] public double AirTemp { get; set; }
    [JsonPropertyName("air_humidity")] public double AirHumidity { get; set; }
    [JsonPropertyName("light_lux")] public double LightLux { get; set; }
    [JsonPropertyName("battery_pct")] public int BatteryPct { get; set; }
    [JsonPropertyName("rssi_dbm")] public int RssiDbm { get; set; }

    public TelemetryReading ToReading() => new()
    {
        DeviceId = DeviceId,
        GardenId = GardenId,
        Timestamp = Timestamp,
        SoilMoisture = SoilMoisture,
        AirTemp = AirTemp,
        AirHumidity = AirHumidity,
        LightLux = LightLux,
        BatteryPct = BatteryPct,
        RssiDbm = RssiDbm
    };
}
