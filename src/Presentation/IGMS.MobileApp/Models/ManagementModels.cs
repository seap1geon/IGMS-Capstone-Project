namespace IGMS.MobileApp.Models;

public sealed class GardenSummary
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Location { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public double? ElevationMeters { get; set; }
    public string? Description { get; set; }
    public int ParcelCount { get; set; }
    public double TotalParcelAreaSquareMeters { get; set; }
    public string? MediaPath { get; set; }
}

public sealed class GardenUpsertDto
{
    public string Name { get; set; } = string.Empty;
    public string? Location { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public double? ElevationMeters { get; set; }
    public string? Description { get; set; }
    public string? MediaPath { get; set; }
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
    public string? MediaPath { get; set; }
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
    public string? MediaPath { get; set; }
    public List<int> DeviceIds { get; set; } = [];
}

public sealed class ManagedDevice
{
    public int Id { get; set; }
    public string DeviceCode { get; set; } = string.Empty;
    public string? DeviceType { get; set; } = "SensorNode";
    public string Status { get; set; } = "Active";
    public DateTime? LastTelemetryUtc { get; set; }
    public bool IsOnline => LastTelemetryUtc.HasValue
        && TelemetryTimestamp.AsUtc(LastTelemetryUtc.Value) >= DateTime.UtcNow.AddMinutes(-15);
    public int GardenId { get; set; }
    public int? ParcelId { get; set; }
    public string? FirmwareVersion { get; set; } = "v1.0-esp32";
    public string? Description { get; set; }
    public DateTime? InstallDate { get; set; }
}

public sealed class DeviceMutationRequest
{
    public string? DeviceCode { get; set; }
    public string? DeviceType { get; set; }
    public int GardenId { get; set; }
    public int? ParcelId { get; set; }
    public DateTime? InstallDate { get; set; }
    public string? Description { get; set; }
    public string? FirmwareVersion { get; set; }
    public string? Status { get; set; }
}

public sealed class GardenStaffSummary
{
    public int GardenId { get; set; }
    public string GardenName { get; set; } = string.Empty;
    public string? Location { get; set; }
    public int ManagerCount { get; set; }
    public int FarmerCount { get; set; }
    public List<string> ManagerNames { get; set; } = [];
}

public sealed class GardenStaffDetail
{
    public int GardenId { get; set; }
    public string GardenName { get; set; } = string.Empty;
    public string? Location { get; set; }
    public bool CanManageManagers { get; set; }
    public List<GardenManagerInfo> Managers { get; set; } = [];
    public List<GardenFarmerInfo> Farmers { get; set; } = [];
}

public sealed class GardenManagerInfo
{
    public string UserId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public DateTime StartedAt { get; set; }
    public string? AssignedByName { get; set; }
}

public sealed class GardenFarmerInfo
{
    public string UserId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public bool PendingActivation { get; set; }
    public List<GardenFarmerParcelInfo> Parcels { get; set; } = [];
}

public sealed class GardenFarmerParcelInfo
{
    public int ParcelId { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class StaffCandidate
{
    public string UserId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public int? CurrentGardenId { get; set; }
    public string? CurrentGardenName { get; set; }
    public bool Available { get; set; }
}

public sealed class StaffMemberRequest
{
    public string UserId { get; set; } = string.Empty;
}

public sealed class StaffActionResponse
{
    public string Message { get; set; } = string.Empty;
}

public sealed class InviteFarmerRequest
{
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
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

public sealed class AutoIrrigationRuleModel
{
    public int Id { get; set; }
    public int GardenId { get; set; }
    public string GardenName { get; set; } = string.Empty;
    public string RuleName { get; set; } = "Tưới Phun Sương Vi Hạt Bù Ẩm Đất Sâm";
    public string TargetDeviceCode { get; set; } = "ESP32_ZONE_A_01";
    public string ParcelName { get; set; } = "Lô A1";
    public int? ParcelId { get; set; }
    public double DryThreshold { get; set; } = 50.0;
    public double WetThreshold { get; set; } = 75.0;
    public int PumpDurationSeconds { get; set; } = 15;
    public int CooldownSeconds { get; set; } = 60;
    public bool IsEnabled { get; set; } = true;
    public bool IsSynced { get; set; } = true;
    public DateTime? LastSyncedAt { get; set; } = DateTime.Now;
    public string ScheduleType { get; set; } = "Tự Động 24/7 (AI Guard)";
}

public sealed record RegisterUserRequest(string Email, string FullName, string Role, int? AssignedGardenId);
public sealed class InvitationResponse
{
    public string UserId { get; set; } = string.Empty;
    public bool EmailSent { get; set; }
    public string Message { get; set; } = string.Empty;
}
