using System.ComponentModel.DataAnnotations;

namespace IGMS.Application.DTOs;

public sealed class GardenUpsertDto
{
    [Required, StringLength(200)]
    public string Name { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Location { get; set; }

    public double? Latitude { get; set; }
    public double? Longitude { get; set; }

    [Range(0, 9000)]
    public double? ElevationMeters { get; set; }

    [StringLength(1000)]
    public string? Description { get; set; }

    [StringLength(500)]
    public string? MediaPath { get; set; }

    public List<InitialParcelDto> InitialParcels { get; set; } = new();
}

public sealed class InitialParcelDto
{
    [StringLength(200)]
    public string Name { get; set; } = string.Empty;

    [Range(0.01, 100000000)]
    public double? AreaSquareMeters { get; set; }

    [StringLength(100)]
    public string? SoilType { get; set; }

    [StringLength(1000)]
    public string? Description { get; set; }

    [Range(0, 100)]
    public double IrrigationThreshold { get; set; } = 65;
}

public sealed class GardenResponseDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Location { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public double? ElevationMeters { get; set; }
    public string? Description { get; set; }
    public string? MediaPath { get; set; }
    public int ParcelCount { get; set; }
    public double TotalParcelAreaSquareMeters { get; set; }
}
