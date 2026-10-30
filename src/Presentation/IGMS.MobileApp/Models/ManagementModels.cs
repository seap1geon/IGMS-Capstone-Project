namespace IGMS.MobileApp.Models;

public sealed class GardenSummary
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Location { get; set; }
    public double? ElevationMeters { get; set; }
    public int ParcelCount { get; set; }
    public double TotalParcelAreaSquareMeters { get; set; }
}

public sealed class ParcelSummary
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string GardenName { get; set; } = string.Empty;
    public int? PlantCount { get; set; }
    public string CultivationStatus { get; set; } = string.Empty;
    public double? AreaSquareMeters { get; set; }
}

public sealed class ManagedDevice
{
    public int Id { get; set; }
    public string DeviceCode { get; set; } = string.Empty;
    public string? DeviceType { get; set; }
    public string Status { get; set; } = string.Empty;
    public int GardenId { get; set; }
}

public sealed class CurrentUser
{
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public List<string> Roles { get; set; } = [];
    public int? AssignedGardenId { get; set; }
}

public sealed record RegisterUserRequest(string Email, string FullName, string Role, int? AssignedGardenId);
