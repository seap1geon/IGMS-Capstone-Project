using System.ComponentModel.DataAnnotations;

namespace IGMS.Application.DTOs;

public sealed record FarmAssistantQuestion(int ParcelId, long? AlertId, [StringLength(400)] string? Question)
{
    public FarmAssistantContext? Context { get; init; }
    public int? IrrigationDeviceId { get; init; }
    [MaxLength(6)] public FarmAssistantTurn?[]? History { get; init; }
}
public sealed record FarmAssistantTurn([StringLength(9)] string Role, [StringLength(300)] string Text);
public sealed record FarmAssistantParcel(int Id, string Name, string? GardenName = null);
public sealed record FarmAssistantReply(int ParcelId, string ParcelName, string Mode, IReadOnlyList<string> Evidence);
public sealed record FarmAssistantChatReply(
    int ParcelId, string ParcelName, string Mode, string Message, IReadOnlyList<string> Evidence, string? NextCheck,
    FarmAssistantContext? Context = null, FarmAssistantChartLink? Chart = null, string? Source = null,
    string? ActiveAlertId = null, bool OpenChart = false);

public sealed record FarmAssistantContext(
    [StringLength(16)] string Intent, DateTimeOffset From, DateTimeOffset To);

public sealed record FarmAssistantChartLink(
    string Metric, DateTimeOffset From, DateTimeOffset To, string? AlertId);

public sealed record FarmAssistantChartPoint(DateTimeOffset At, double? Value);
public sealed record FarmAssistantChart(
    int ParcelId, string ParcelName, string Metric, DateTimeOffset From, DateTimeOffset To, int IntervalMinutes,
    DateTimeOffset? AlertAt, IReadOnlyList<FarmAssistantChartPoint> Points);
