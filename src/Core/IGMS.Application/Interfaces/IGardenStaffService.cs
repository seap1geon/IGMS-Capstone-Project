using IGMS.Application.DTOs;

namespace IGMS.Application.Interfaces;

/// <summary>
/// Garden staffing rules shared by the WebAdmin portal and the WebApi (mobile):
/// - FarmManagers are assigned to gardens by a SystemAdmin (many-to-many, with history);
/// - a Farmer belongs to one garden at a time; a SystemAdmin or a FarmManager of that garden adds or removes them;
/// - removing a Farmer from a garden ends all of their parcel assignments in that garden.
/// </summary>
public interface IGardenStaffService
{
    Task<IReadOnlyList<GardenStaffSummaryDto>> GetOverviewAsync(StaffActor actor, CancellationToken ct);
    Task<GardenStaffDto?> GetStaffAsync(int gardenId, StaffActor actor, CancellationToken ct);
    Task<IReadOnlyList<StaffCandidateDto>> GetFarmerCandidatesAsync(int gardenId, StaffActor actor, string? search, CancellationToken ct);
    Task<IReadOnlyList<StaffCandidateDto>> GetManagerCandidatesAsync(int gardenId, StaffActor actor, string? search, CancellationToken ct);
    Task<StaffResult> AddFarmerAsync(int gardenId, string farmerId, StaffActor actor, CancellationToken ct);
    Task<StaffResult> RemoveFarmerAsync(int gardenId, string farmerId, StaffActor actor, CancellationToken ct);
    Task<StaffResult> InviteFarmerAsync(int gardenId, InviteFarmerRequest request, StaffActor actor, CancellationToken ct);
    Task<StaffResult> AddManagerAsync(int gardenId, string managerId, StaffActor actor, CancellationToken ct);
    Task<StaffResult> RemoveManagerAsync(int gardenId, string managerId, StaffActor actor, CancellationToken ct);
}
