namespace IGMS.Application.Interfaces;

public sealed record RecordParcelDiseaseRequest(
    int ParcelId,
    string DiseaseCode,
    DateTime DetectedOn,
    int? AffectedPlants,
    string Severity,
    string? Measures,
    string? IrrigationAction,
    string ActorUserId,
    string? ActorDisplay,
    bool NotifyManagers);

public sealed record ResolveParcelDiseaseRequest(
    int ParcelId,
    long RecordId,
    string? Note,
    bool? ResumeAuto,
    string ActorUserId,
    string? ActorDisplay,
    bool NotifyManagers);

public sealed record ParcelDiseaseOperationResult(
    bool Succeeded,
    string Message,
    long? RecordId = null,
    bool NotFound = false);

/// <summary>
/// Shared business logic for recording and resolving parcel ginseng diseases across FarmManager and Farmer.
/// </summary>
public interface IParcelDiseaseService
{
    Task<ParcelDiseaseOperationResult> RecordAsync(RecordParcelDiseaseRequest request, CancellationToken ct = default);
    Task<ParcelDiseaseOperationResult> ResolveAsync(ResolveParcelDiseaseRequest request, CancellationToken ct = default);
}
