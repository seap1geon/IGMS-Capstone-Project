namespace IGMS.MobileApp.Models;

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
    public List<FarmerDevice> Devices { get; set; } = [];
}

public sealed class FarmerDevice
{
    public string DeviceCode { get; set; } = string.Empty;
    public string? DeviceType { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTime? LastReadingAt { get; set; }
    public double? SoilMoisture { get; set; }
    public double? AirTemperature { get; set; }
    public double? AirHumidity { get; set; }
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
}

public sealed class FarmerJournal
{
    public long Id { get; set; }
    public DateTime EntryDate { get; set; }
    public string ActivityType { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public string? PhotoUrl { get; set; }
}

public sealed record IrrigationRequest(string DeviceId, int RelayId, string Action, int DurationSec);
public sealed record JournalRequest(DateTime EntryDate, string ActivityType, string? Notes, string? PhotoUrl);
