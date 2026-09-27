using IGMS.Application.DTOs;

namespace IGMS.WebAdmin.Models;

public sealed class GardenPageViewModel
{
    public IReadOnlyList<GardenResponseDto> Gardens { get; set; } = Array.Empty<GardenResponseDto>();
}

public sealed class FarmManagerGardensPageViewModel
{
    public IReadOnlyList<GardenResponseDto> Gardens { get; set; } = Array.Empty<GardenResponseDto>();
    public IReadOnlyList<ParcelResponseDto> Parcels { get; set; } = Array.Empty<ParcelResponseDto>();
    public IReadOnlyList<ParcelDeviceDto> AssignableDevices { get; set; } = Array.Empty<ParcelDeviceDto>();
}

public sealed class ParcelPageViewModel
{
    public IReadOnlyList<ParcelResponseDto> Parcels { get; set; } = Array.Empty<ParcelResponseDto>();
    public IReadOnlyList<GardenSummaryDto> Gardens { get; set; } = Array.Empty<GardenSummaryDto>();
    public IReadOnlyList<IGMS.Application.DTOs.ParcelDeviceDto> Devices { get; set; } = Array.Empty<IGMS.Application.DTOs.ParcelDeviceDto>();
    public int? SelectedGardenId { get; set; }
    public string? SelectedGardenName { get; set; }
}
