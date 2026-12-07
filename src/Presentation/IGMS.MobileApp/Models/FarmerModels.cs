using IGMS.MobileApp.Services;

namespace IGMS.MobileApp.Models;

public sealed class FarmerContext
{
    public string UserName { get; set; } = string.Empty;
    public string UserRole { get; set; } = string.Empty;
    public string? GardenName { get; set; }
    public string? GardenLocation { get; set; }
    public double? GardenElevation { get; set; }
    public bool HasAssignedParcels { get; set; } = true;
}

public sealed class FarmerDashboard
{
    public string GardenName { get; set; } = "Vườn chưa được gán";
    public string? Location { get; set; }
    public double? SoilMoisture { get; set; }
    public double? AirTemperature { get; set; }
    public double? AirHumidity { get; set; }
    public string? LatestCommandStatus { get; set; }
    public string? LatestCommandAction { get; set; }
    public int UnacknowledgedAlertCount { get; set; }
    public int TreatingDiseaseCount { get; set; }
    public List<FarmerDevice> Devices { get; set; } = [];
    public List<FarmerParcelDetail> Parcels { get; set; } = [];
}

public sealed class FarmerParcelDetail
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public double? AreaSquareMeters { get; set; }
    public int? PlantCount { get; set; }
    public string? SoilType { get; set; }
    public string? Description { get; set; }
    public double IrrigationThreshold { get; set; }
    public string CultivationStatus { get; set; } = string.Empty;
    public List<string> DeviceCodes { get; set; } = [];
    public double? AvgSoilMoisture { get; set; }
    public double? AvgAirTemp { get; set; }
    public int TotalDevices { get; set; }
    public int OnlineDevices { get; set; }
    public bool IsIrrigating { get; set; }
    public List<string> ActiveDiseases { get; set; } = [];
    public int TreatingDiseaseCount { get; set; }
    public bool HasDiseaseLock { get; set; }
}

public sealed record FarmerDiseaseOption(string Code, string Name, bool AffectsRoot);
public sealed record FarmerDiseaseSeverityOption(string Code, string Name);
public sealed record FarmerDiseaseParcel(
    int Id,
    string Name,
    bool HasActiveAutoIrrigation,
    bool HasDiseaseLock,
    string IrrigationMode,
    int TreatingCount,
    int TreatingRootCount);
public sealed record FarmerDiseaseRecord(
    long Id,
    int ParcelId,
    string ParcelName,
    string DiseaseCode,
    string DiseaseName,
    bool AffectsRoot,
    DateTime DetectedOn,
    int? AffectedPlants,
    string Severity,
    string SeverityLabel,
    string? Measures,
    string Status,
    string RecordedByUserId,
    string RecordedByName,
    DateTime CreatedAt,
    DateTime? ResolvedAt,
    string? ResolvedByUserId,
    string? ResolvedByName,
    string? ResolutionNote);
public sealed record FarmerDiseaseBoard(
    List<FarmerDiseaseParcel> Parcels,
    List<FarmerDiseaseRecord> Records,
    List<FarmerDiseaseOption> Diseases,
    List<FarmerDiseaseSeverityOption> Severities,
    string TodayVietnam);
public sealed record CreateFarmerDiseaseRequest(
    string DiseaseCode,
    DateTime DetectedOn,
    int? AffectedPlants,
    string Severity,
    string? Measures,
    string? IrrigationAction);
public sealed record ResolveFarmerDiseaseRequest(string? Note, bool? ResumeAuto);
public sealed record FarmerDiseaseActionResponse(long? Id, string Message);

public sealed class FarmerDevice : System.ComponentModel.INotifyPropertyChanged, IThemeAware
{
    private string _deviceCode = string.Empty;
    private string? _deviceType;
    private string _status = string.Empty;
    private DateTime? _lastReadingAt;
    private double? _soilMoisture;
    private double? _airTemperature;
    private double? _airHumidity;
    private int? _batteryPct;
    private double? _lightLux;
    private int? _rssiDbm;
    private int? _parcelId;
    private string? _parcelName;
    private bool _isIrrigating;
    private int _remainingDurationSec;
    private string _switchMode = "AUTO";
    private string _lightStatus = "OFF";
    private string _diseaseWarningText = string.Empty;
    private bool _hasDiseaseWarning;

    public string DeviceCode { get => _deviceCode; set => SetField(ref _deviceCode, value); }
    public string? DeviceType { get => _deviceType; set => SetField(ref _deviceType, value); }
    public string Status { get => _status; set { if (SetField(ref _status, value)) RaiseDeviceStatusProperties(); } }
    public DateTime? LastReadingAt { get => _lastReadingAt; set { if (SetField(ref _lastReadingAt, value)) RaiseDeviceStatusProperties(); } }
    public double? SoilMoisture { get => _soilMoisture; set => SetField(ref _soilMoisture, value); }
    public double? AirTemperature { get => _airTemperature; set => SetField(ref _airTemperature, value); }
    public double? AirHumidity { get => _airHumidity; set => SetField(ref _airHumidity, value); }
    public int? BatteryPct { get => _batteryPct; set => SetField(ref _batteryPct, value); }
    public double? LightLux { get => _lightLux; set => SetField(ref _lightLux, value); }
    public int? RssiDbm { get => _rssiDbm; set => SetField(ref _rssiDbm, value); }
    public int? ParcelId { get => _parcelId; set => SetField(ref _parcelId, value); }
    public string? ParcelName { get => _parcelName; set { if (SetField(ref _parcelName, value)) RaisePropertyChanged(nameof(ParcelDisplayName)); } }
    public string? GardenName { get; set; }
    public bool IsIrrigating { get => _isIrrigating; set { if (SetField(ref _isIrrigating, value)) RaiseIrrigationProperties(); } }
    public int RemainingDurationSec { get => _remainingDurationSec; set { if (SetField(ref _remainingDurationSec, Math.Max(0, value))) RaisePropertyChanged(nameof(IrrigationStatusText)); } }
    public string SwitchMode { get => _switchMode; set => SetField(ref _switchMode, value ?? "AUTO"); }
    public string LightStatus { get => _lightStatus; set => SetField(ref _lightStatus, value ?? "OFF"); }
    public double LightThresholdLow { get; set; } = 200;
    public double LightThresholdHigh { get; set; } = 500;
    public bool IsAutoLightEnabled { get; set; } = true;
    public string DiseaseWarningText { get => _diseaseWarningText; set => SetField(ref _diseaseWarningText, value); }
    public bool HasDiseaseWarning { get => _hasDiseaseWarning; set => SetField(ref _hasDiseaseWarning, value); }
    public bool IsOnline => LastReadingAt.HasValue && (DateTime.UtcNow - TelemetryTimestamp.AsUtc(LastReadingAt.Value)) <= TimeSpan.FromMinutes(15);
    public string DeviceStatusText => IsOnline ? "Trực tuyến" : "Mất kết nối";
    public Microsoft.Maui.Graphics.Color DeviceStatusColor => MobileThemeStyler.IsDarkMode
        ? IsOnline ? Microsoft.Maui.Graphics.Color.FromArgb("#A5D6A7") : Microsoft.Maui.Graphics.Color.FromArgb("#F28B82")
        : IsOnline ? Microsoft.Maui.Graphics.Color.FromArgb("#1B5E20") : Microsoft.Maui.Graphics.Color.FromArgb("#B3261E");
    public Microsoft.Maui.Graphics.Color DeviceStatusBackground => MobileThemeStyler.IsDarkMode
        ? IsOnline ? Microsoft.Maui.Graphics.Color.FromArgb("#22372A") : Microsoft.Maui.Graphics.Color.FromArgb("#3B2726")
        : IsOnline ? Microsoft.Maui.Graphics.Color.FromArgb("#E8F5E9") : Microsoft.Maui.Graphics.Color.FromArgb("#FCE9E7");
    public string ParcelDisplayName => string.IsNullOrWhiteSpace(ParcelName) ? "Chưa gán lô" : ParcelName;
    public string IrrigationStatusText => IsIrrigating
        ? $"Đang tưới ({RemainingDurationSec / 60}:{RemainingDurationSec % 60:00})"
        : "Van: Tắt";
    public Microsoft.Maui.Graphics.Color IrrigationStatusColor => MobileThemeStyler.IsDarkMode
        ? IsIrrigating ? Microsoft.Maui.Graphics.Color.FromArgb("#A5D6A7") : Microsoft.Maui.Graphics.Color.FromArgb("#AAB8AB")
        : IsIrrigating ? Microsoft.Maui.Graphics.Color.FromArgb("#15803D") : Microsoft.Maui.Graphics.Color.FromArgb("#66756B");
    public Microsoft.Maui.Graphics.Color IrrigationStatusBackground => MobileThemeStyler.IsDarkMode
        ? IsIrrigating ? Microsoft.Maui.Graphics.Color.FromArgb("#22372A") : Microsoft.Maui.Graphics.Color.FromArgb("#272D28")
        : IsIrrigating ? Microsoft.Maui.Graphics.Color.FromArgb("#ECFDF5") : Microsoft.Maui.Graphics.Color.FromArgb("#F2F5F2");

    public void OnThemeChanged(bool isDarkMode)
    {
        RaiseDeviceStatusProperties();
        RaiseIrrigationProperties();
    }

    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    private bool SetField<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(propertyName));
        return true;
    }

    private void RaiseDeviceStatusProperties()
    {
        RaisePropertyChanged(nameof(IsOnline));
        RaisePropertyChanged(nameof(DeviceStatusText));
        RaisePropertyChanged(nameof(DeviceStatusColor));
        RaisePropertyChanged(nameof(DeviceStatusBackground));
    }

    private void RaiseIrrigationProperties()
    {
        RaisePropertyChanged(nameof(IrrigationStatusText));
        RaisePropertyChanged(nameof(IrrigationStatusColor));
        RaisePropertyChanged(nameof(IrrigationStatusBackground));
    }

    private void RaisePropertyChanged(string propertyName) => PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(propertyName));
}

public sealed class FarmerAlert
{
    public long Id { get; set; }
    public string? DeviceId { get; set; }
    public string AlertType { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string Severity { get; set; } = string.Empty;
    public bool IsAcknowledged { get; set; }
    public DateTime TriggeredAt { get; set; }
    public DateTime? AcknowledgedAt { get; set; }
    public string? AcknowledgedByUserId { get; set; }
    public int? ParcelId { get; set; }
    public DateTime? RecoveredAt { get; set; }
    public int? ClimateProfileId { get; set; }
}

public sealed class PagedResult<T>
{
    public List<T> Items { get; set; } = [];
    public int TotalCount { get; set; }
}

public sealed class FarmerReportSummary
{
    public DateTime PeriodStartUtc { get; set; }
    public DateTime PeriodEndUtc { get; set; }
    public int TelemetryCount { get; set; }
    public double? AverageAirTemperature { get; set; }
    public double? AverageSoilMoisture { get; set; }
    public double? AverageAirHumidity { get; set; }
    public double? SensorDataQuality { get; set; }
    public int AlertCount { get; set; }
    public int AcknowledgedAlertCount { get; set; }
    public int SuccessfulCommandCount { get; set; }
    public double? MinAirTemperature { get; set; }
    public double? MaxAirTemperature { get; set; }
    public double? MinSoilMoisture { get; set; }
    public double? MaxSoilMoisture { get; set; }
    public double? AverageLightLux { get; set; }
    public double? OptimalClimatePercentage { get; set; }
    public int TotalIrrigationCount { get; set; }
    public double TotalIrrigationMinutes { get; set; }
    public int AutoIrrigationCount { get; set; }
    public int ManualIrrigationCount { get; set; }
    public List<FarmerParcelComparison> ParcelComparisons { get; set; } = [];
    public List<FarmerRecentIrrigation> RecentIrrigations { get; set; } = [];
    public List<string> SmartInsights { get; set; } = [];
}

public sealed class FarmerEnvironmentPoint
{
    public DateTime Date { get; set; }
    public double SoilMoisture { get; set; }
    public double AirTemperature { get; set; }
    public double AirHumidity { get; set; }
    public double LightLux { get; set; }
    public double IrrigationMinutes { get; set; }
}

public sealed class FarmerParcelComparison
{
    public int ParcelId { get; set; }
    public string ParcelName { get; set; } = string.Empty;
    public int DeviceCount { get; set; }
    public double? AverageSoilMoisture { get; set; }
    public double? AverageAirTemperature { get; set; }
    public int IrrigationCount { get; set; }
    public double IrrigationMinutes { get; set; }
    public int AlertCount { get; set; }
    public string Status { get; set; } = string.Empty;
    public bool IsLowestSoil { get; set; }
}

public sealed class FarmerRecentIrrigation
{
    public string CommandId { get; set; } = string.Empty;
    public string DeviceId { get; set; } = string.Empty;
    public string? ParcelName { get; set; }
    public int DurationSec { get; set; }
    public string CommandSource { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime CommandSentAt { get; set; }
}

public sealed class FarmerJournal
{
    public long Id { get; set; }
    public DateTime EntryDate { get; set; }
    public string ActivityType { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public string? PhotoUrl { get; set; }
    public int? ParcelId { get; set; }
}

public sealed record IrrigationRequest(string DeviceId, int RelayId, string Action, int DurationSec);
public sealed record JournalRequest(DateTime EntryDate, string ActivityType, string? Notes, string? PhotoUrl, int? ParcelId = null);
