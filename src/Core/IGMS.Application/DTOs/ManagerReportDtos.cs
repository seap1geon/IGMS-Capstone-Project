namespace IGMS.Application.DTOs;

/// <summary>Who is asking for a manager report. A SystemAdmin sees every garden; a FarmManager sees the gardens assigned to them.</summary>
public sealed record ManagerScopeActor(string UserId, bool IsAdmin);

/// <summary>Report filter. Times are UTC. Leave GardenId and ParcelId empty for every managed garden.</summary>
public sealed record ManagerReportQuery(DateTime FromUtc, DateTime ToUtc, int? GardenId = null, int? ParcelId = null)
{
    public const int MaxDays = 92;

    /// <summary>Returns an error message when the range is unusable, otherwise null.</summary>
    public string? Validate()
    {
        if (FromUtc == default || ToUtc == default) return "Chọn khoảng thời gian báo cáo.";
        if (ToUtc <= FromUtc) return "Ngày kết thúc phải sau ngày bắt đầu.";
        if (ToUtc - FromUtc > TimeSpan.FromDays(MaxDays)) return $"Khoảng báo cáo tối đa {MaxDays} ngày.";
        return null;
    }

    /// <summary>Copy with both times converted to UTC (model binding can produce Local or Unspecified kinds).</summary>
    public ManagerReportQuery Normalize() => this with { FromUtc = AsUtc(FromUtc), ToUtc = AsUtc(ToUtc) };

    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}

public sealed record ManagerReportParcelOption(int Id, string Name, int DeviceCount);

public sealed record ManagerReportGardenOption(int Id, string Name, IReadOnlyList<ManagerReportParcelOption> Parcels);

public sealed record ManagerReportScopeDto(IReadOnlyList<ManagerReportGardenOption> Gardens);

/// <summary>One chart bucket (hour or Vietnam calendar day). Null values mean no telemetry in the bucket.</summary>
public sealed record ManagerReportPointDto(
    DateTime Date,
    string Label,
    double? SoilMoisture,
    double? AirTemperature,
    double? AirHumidity,
    double? LightLux,
    double IrrigationMinutes,
    int Samples);

public sealed record ManagerReportSeriesDto(string Granularity, IReadOnlyList<ManagerReportPointDto> Points);

public sealed record ManagerReportSummaryDto(
    DateTime PeriodStartUtc,
    DateTime PeriodEndUtc,
    string ScopeName,
    int GardenCount,
    int ParcelCount,
    int DeviceCount,
    int TelemetryCount,
    double? OptimalClimatePercentage,
    double? AverageSoilMoisture,
    double? MinSoilMoisture,
    double? MaxSoilMoisture,
    double? AverageAirTemperature,
    double? MinAirTemperature,
    double? MaxAirTemperature,
    double? AverageAirHumidity,
    double? AverageLightLux,
    double? SensorDataQuality,
    int TotalIrrigationCount,
    double TotalIrrigationMinutes,
    int AutoIrrigationCount,
    int ManualIrrigationCount,
    int AlertCount,
    int AcknowledgedAlertCount,
    int CriticalAlertCount);

public sealed record ManagerAlertDto(
    long Id,
    string? DeviceId,
    string AlertType,
    string Message,
    string Severity,
    bool IsAcknowledged,
    DateTime TriggeredAt,
    DateTime? AcknowledgedAt,
    DateTime? RecoveredAt,
    int? ParcelId);

public sealed record ManagerAlertPageDto(
    IReadOnlyList<ManagerAlertDto> Items,
    int TotalCount,
    int AllCount,
    int OpenCount,
    int AcknowledgedCount,
    int Page,
    int PageSize);
