using System.Security.Claims;
using IGMS.Application.DTOs;

namespace IGMS.Application.Interfaces;

public interface IIrrigationCommandService
{
    Task<IrrigationResult> SubmitAsync(ClaimsPrincipal actor, IrrigationRequest request, string? requestKey, CancellationToken ct = default);
    Task<IrrigationResult> GetAsync(ClaimsPrincipal actor, string commandId, CancellationToken ct = default);
    Task<IrrigationTargets> GetTargetsAsync(ClaimsPrincipal actor, CancellationToken ct = default);
    Task<LightThresholdResult> UpdateLightThresholdAsync(ClaimsPrincipal actor, LightThresholdRequest request, CancellationToken ct = default);
    Task<bool> HandleAckAsync(string topic, CommandAckDto ack, CancellationToken ct = default);
    Task<int> ExpireAsync(CancellationToken ct = default);
}

public sealed record IrrigationRequest(int? GardenId, string DeviceId, int RelayId, string Action, int DurationSec);
public sealed record LightThresholdRequest(string DeviceId, double LowThreshold, double HighThreshold, bool? IsAutoLightEnabled = true, int? GardenId = null);
public sealed record LightThresholdResult(int StatusCode, string Message, double? Low = null, double? High = null);
public sealed record IrrigationResult(int StatusCode, string Message, IrrigationStatus? Command = null);
public sealed record IrrigationStatus(string CommandId, int GardenId, string DeviceId, int RelayId,
    string Action, int DurationSec, string Status, string StatusLabel, DateTime SentAt,
    DateTime? AcknowledgedAt, string? FailureReason, bool CompletionConfirmed = false);
public sealed record IrrigationTarget(int GardenId, string GardenName, string DeviceId);
public sealed record IrrigationTargets(bool CanStart, int MaxDurationSeconds, IReadOnlyList<IrrigationTarget> Devices);
