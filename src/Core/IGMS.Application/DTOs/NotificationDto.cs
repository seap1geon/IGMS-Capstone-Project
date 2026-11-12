namespace IGMS.Application.DTOs;

public sealed record NotificationDto(
    string Id,
    int GardenId,
    string GardenName,
    int? DeviceRecordId,
    string? DeviceCode,
    string Type,
    string Message,
    string Severity,
    DateTime TriggeredAt,
    DateTime? ReadAt);

public sealed record NotificationPage(
    IReadOnlyList<NotificationDto> Items, int Page, int PageSize, int TotalCount);
