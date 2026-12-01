using System.ComponentModel.DataAnnotations;

namespace IGMS.Application.DTOs;

public sealed class ParcelUpsertDto : IValidatableObject
{
    [Range(1, int.MaxValue)]
    public int GardenId { get; set; }

    [Required(ErrorMessage = "Hãy nhập tên lô."), StringLength(EntityNameRules.ParcelNameMax, ErrorMessage = "Tên lô tối đa 100 ký tự.")]
    public string Name { get; set; } = string.Empty;

    [Range(0.01, 100000000, ErrorMessage = "Diện tích lô phải lớn hơn 0 m².")]
    public double? AreaSquareMeters { get; set; }

    [Range(0, 100000000, ErrorMessage = "Số cây không được âm.")]
    public int? PlantCount { get; set; }

    [StringLength(100)]
    public string? SoilType { get; set; }

    [StringLength(1000)]
    public string? Description { get; set; }

    [Range(0, 100)]
    public double IrrigationThreshold { get; set; } = 65;

    [Required, RegularExpression("^(Growing|Dormant|Harvested|Inactive)$")]
    public string CultivationStatus { get; set; } = "Growing";

    public List<int> DeviceIds { get; set; } = new();
    public List<ParcelDeviceConfigurationDto> DeviceConfigurations { get; set; } = new();
    public bool AddNewDevice { get; set; }
    public ParcelDeviceDraftDto NewDevice { get; set; } = new();

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var nameError = EntityNameRules.ValidateParcelName(Name);
        if (nameError != null)
            yield return new ValidationResult(nameError, new[] { nameof(Name) });
    }
}

public sealed class ParcelDeviceConfigurationDto
{
    public int Id { get; set; }
    [StringLength(100)]
    public string? DeviceType { get; set; }
    public DateTime? InstallDate { get; set; }
    [StringLength(1000)]
    public string? Description { get; set; }
}

public sealed class ParcelDeviceDraftDto
{
    [StringLength(100)]
    public string? DeviceCode { get; set; }
    [StringLength(100)]
    public string? DeviceType { get; set; }
    public DateTime? InstallDate { get; set; }
    [StringLength(1000)]
    public string? Description { get; set; }
}

public sealed class ParcelResponseDto
{
    public int Id { get; set; }
    public int GardenId { get; set; }
    public string GardenName { get; set; } = string.Empty;
    public string? GardenLocation { get; set; }
    public double? GardenElevationMeters { get; set; }
    public string Name { get; set; } = string.Empty;
    public double? AreaSquareMeters { get; set; }
    public int? PlantCount { get; set; }
    public string? SoilType { get; set; }
    public string? Description { get; set; }
    public double IrrigationThreshold { get; set; }
    public string CultivationStatus { get; set; } = string.Empty;
    public ParcelAssignmentDto? FarmerAssignment { get; set; }
    public List<ParcelDeviceDto> Devices { get; set; } = new();
}

public sealed class ParcelDeviceDto
{
    public int Id { get; set; }
    public int GardenId { get; set; }
    public string DeviceCode { get; set; } = string.Empty;
    public string? DeviceType { get; set; }
    public string Status { get; set; } = string.Empty;
    public int? ParcelId { get; set; }
    public DateTime? InstallDate { get; set; }
    public string? FirmwareVersion { get; set; }
    public string? Description { get; set; }
}

public sealed class GardenSummaryDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Location { get; set; }
    public double? ElevationMeters { get; set; }
}

public sealed record ParcelFarmerDto(string Id, string Name, int GardenId);
public sealed record ParcelAssignmentDto(long Id, string FarmerId, string FarmerName, DateTime StartedAt, DateTime? EndedAt, string AssignedByUserId, string? EndedByUserId, bool IsEffective);
public sealed record SetParcelFarmerRequest([StringLength(450)] string? FarmerId, long? ExpectedAssignmentId);
