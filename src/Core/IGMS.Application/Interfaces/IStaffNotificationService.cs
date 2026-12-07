namespace IGMS.Application.Interfaces;

/// <summary>
/// Sends both in-app bell notifications and emails when garden or staff assignments change.
/// </summary>
public interface IStaffNotificationService
{
    Task NotifyManagerAssignedAsync(int gardenId, string gardenName, string managerUserId, string? actorUserId, string? actorDisplay, CancellationToken ct = default);
    Task NotifyManagerRemovedAsync(int gardenId, string gardenName, string managerUserId, string? actorUserId, string? actorDisplay, CancellationToken ct = default);
    Task NotifyFarmerAssignedAsync(int gardenId, string gardenName, string farmerUserId, string? actorUserId, string? actorDisplay, CancellationToken ct = default);
    Task NotifyFarmerRemovedAsync(int gardenId, string gardenName, string farmerUserId, int endedParcelCount, string? actorUserId, string? actorDisplay, CancellationToken ct = default);
    Task NotifyDiseaseRecordedAsync(int gardenId, string gardenName, string parcelName, string diseaseName, string severityLabel, string? irrigationNote, string? actorUserId, string? actorDisplay, CancellationToken ct = default);
    Task NotifyDiseaseResolvedAsync(int gardenId, string gardenName, string parcelName, string diseaseName, string? resolutionNote, string? actorUserId, string? actorDisplay, CancellationToken ct = default);
}
