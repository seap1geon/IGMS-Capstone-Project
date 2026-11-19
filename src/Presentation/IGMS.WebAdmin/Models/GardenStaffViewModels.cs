using IGMS.Application.DTOs;

namespace IGMS.WebAdmin.Models;

public sealed class GardenStaffPageViewModel
{
    public IReadOnlyList<GardenStaffSummaryDto> Gardens { get; init; } = [];
    public GardenStaffDto? Selected { get; init; }
    public bool IsAdmin { get; init; }
}
