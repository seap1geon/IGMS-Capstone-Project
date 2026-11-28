using System.ComponentModel.DataAnnotations;

namespace IGMS.Application.DTOs;

public sealed class GardenUpsertDto : IValidatableObject
{
    [Required(ErrorMessage = "Hãy nhập tên vườn."), StringLength(EntityNameRules.GardenNameMax, ErrorMessage = "Tên vườn tối đa 150 ký tự.")]
    public string Name { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Location { get; set; }

    public double? Latitude { get; set; }
    public double? Longitude { get; set; }

    [Range(EntityNameRules.ElevationMin, EntityNameRules.ElevationMax, ErrorMessage = "Độ cao ASL phải nằm trong khoảng 0 – 3.500 m.")]
    public double? ElevationMeters { get; set; }

    [StringLength(1000)]
    public string? Description { get; set; }

    [StringLength(500)]
    public string? MediaPath { get; set; }

    public List<InitialParcelDto> InitialParcels { get; set; } = new();

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var error = GardenLocationRules.Validate(Latitude, Longitude);
        if (error != null)
            yield return new ValidationResult(error, new[] { nameof(Latitude), nameof(Longitude) });

        var nameError = EntityNameRules.ValidateGardenName(Name);
        if (nameError != null)
            yield return new ValidationResult(nameError, new[] { nameof(Name) });

        // Lô khai báo kèm khi tạo vườn: đúng quy tắc tên lô và không trùng nhau trong cùng vườn.
        var initialNames = (InitialParcels ?? new List<InitialParcelDto>())
            .Select(p => EntityNameRules.Normalize(p.Name))
            .Where(n => n.Length > 0)
            .ToList();
        foreach (var parcelName in initialNames)
        {
            var parcelError = EntityNameRules.ValidateParcelName(parcelName);
            if (parcelError != null)
            {
                yield return new ValidationResult($"{parcelError} ({parcelName})", new[] { nameof(InitialParcels) });
                yield break;
            }
        }
        var duplicate = initialNames.GroupBy(n => n, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (duplicate != null)
            yield return new ValidationResult(EntityNameRules.ParcelDuplicateMessage(duplicate.Key), new[] { nameof(InitialParcels) });
    }
}

/// <summary>
/// Shared rules for garden coordinates and the Google Maps links built from them.
/// Coordinates are WGS84 decimal degrees, the same system used by Google Maps and phone GPS.
/// </summary>
public static class GardenLocationRules
{
    // Bounding box of mainland Vietnam and its near-shore islands. Gardens outside it are data-entry mistakes.
    public const double MinLatitude = 8.0;
    public const double MaxLatitude = 23.5;
    public const double MinLongitude = 102.0;
    public const double MaxLongitude = 110.5;

    public static string? Validate(double? latitude, double? longitude)
    {
        if (latitude.HasValue != longitude.HasValue)
            return "Cần nhập đủ cả vĩ độ và kinh độ, hoặc bỏ trống cả hai.";
        if (!latitude.HasValue || !longitude.HasValue)
            return null;

        var lat = latitude.Value;
        var lng = longitude.Value;
        if (double.IsNaN(lat) || double.IsInfinity(lat) || double.IsNaN(lng) || double.IsInfinity(lng))
            return "Tọa độ không hợp lệ.";
        if (lat is < -90 or > 90)
            return "Vĩ độ phải nằm trong khoảng -90 đến 90.";
        if (lng is < -180 or > 180)
            return "Kinh độ phải nằm trong khoảng -180 đến 180.";
        if (lat is < MinLatitude or > MaxLatitude || lng is < MinLongitude or > MaxLongitude)
            return "Tọa độ nằm ngoài lãnh thổ Việt Nam. Hãy kiểm tra lại vị trí vườn (có thể bạn đã đảo ngược vĩ độ và kinh độ).";
        return null;
    }

    /// <summary>Opens the garden on Google Maps. Falls back to the address text when no coordinates exist.</summary>
    public static string? GoogleMapsSearchUrl(double? latitude, double? longitude, string? address)
    {
        var query = ToQuery(latitude, longitude, address);
        return query == null ? null : $"https://www.google.com/maps/search/?api=1&query={Uri.EscapeDataString(query)}";
    }

    /// <summary>Directions from the user's current position (origin omitted) to the garden.</summary>
    public static string? GoogleMapsDirectionsUrl(double? latitude, double? longitude, string? address)
    {
        var destination = ToQuery(latitude, longitude, address);
        return destination == null ? null : $"https://www.google.com/maps/dir/?api=1&destination={Uri.EscapeDataString(destination)}&travelmode=driving";
    }

    private static string? ToQuery(double? latitude, double? longitude, string? address)
    {
        if (latitude.HasValue && longitude.HasValue)
            return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{latitude.Value:0.######},{longitude.Value:0.######}");
        return string.IsNullOrWhiteSpace(address) ? null : address.Trim();
    }
}

public sealed class InitialParcelDto
{
    [StringLength(EntityNameRules.ParcelNameMax, ErrorMessage = "Tên lô tối đa 100 ký tự.")]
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
