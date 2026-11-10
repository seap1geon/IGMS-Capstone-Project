namespace IGMS.MobileApp.Models;

public sealed class GardenSummary
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Location { get; set; }
    public double? ElevationMeters { get; set; }
    public string? Description { get; set; }
    public int ParcelCount { get; set; }
    public double TotalParcelAreaSquareMeters { get; set; }
}

public sealed class GardenUpsertDto
{
    public string Name { get; set; } = string.Empty;
    public string? Location { get; set; }
    public double? ElevationMeters { get; set; }
    public string? Description { get; set; }
}

public sealed class ParcelSummary
{
    public int Id { get; set; }
    public int GardenId { get; set; }
    public string GardenName { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int? PlantCount { get; set; }
    public string CultivationStatus { get; set; } = "Growing";
    public double? AreaSquareMeters { get; set; }
    public double IrrigationThreshold { get; set; } = 65;
    public string? SoilType { get; set; }
    public string? Description { get; set; }
    public List<ManagedDevice> Devices { get; set; } = [];
}

public sealed class ParcelUpsertDto
{
    public int GardenId { get; set; }
    public string Name { get; set; } = string.Empty;
    public double? AreaSquareMeters { get; set; }
    public int? PlantCount { get; set; }
    public string? SoilType { get; set; }
    public string? Description { get; set; }
    public double IrrigationThreshold { get; set; } = 65;
    public string CultivationStatus { get; set; } = "Growing";
    public List<int> DeviceIds { get; set; } = [];
}

public sealed class ManagedDevice
{
    public int Id { get; set; }
    public string DeviceCode { get; set; } = string.Empty;
    public string? DeviceType { get; set; } = "SensorNode";
    public string Status { get; set; } = "Active";
    public int GardenId { get; set; }
    public int? ParcelId { get; set; }
    public string? FirmwareVersion { get; set; } = "v1.0-esp32";
    public string? Description { get; set; }
    public DateTime? InstallDate { get; set; }
}

public sealed class DeviceHistoryItem
{
    public long Id { get; set; }
    public string DeviceId { get; set; } = string.Empty;
    public int GardenId { get; set; }
    public DateTime Timestamp { get; set; }
    public double SoilMoisture { get; set; }
    public double AirTemp { get; set; }
    public double AirHumidity { get; set; }
    public double LightLux { get; set; }
    public int BatteryPct { get; set; }
    public int RssiDbm { get; set; }
}

public sealed class CurrentUser
{
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public List<string> Roles { get; set; } = [];
    public int? AssignedGardenId { get; set; }
}

public sealed record RegisterUserRequest(string Email, string FullName, string Role, int? AssignedGardenId);
