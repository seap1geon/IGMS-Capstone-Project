using System.ComponentModel.DataAnnotations;

namespace IGMS.Application.DTOs;

/// <summary>People of one garden: its FarmManagers and the Farmers who belong to it.</summary>
public sealed record GardenStaffDto(
    int GardenId,
    string GardenName,
    string? Location,
    bool CanManageManagers,
    IReadOnlyList<GardenManagerDto> Managers,
    IReadOnlyList<GardenFarmerDto> Farmers);

public sealed record GardenManagerDto(string UserId, string FullName, string Email, string Source, DateTime StartedAt, string? AssignedByName);

public sealed record GardenFarmerDto(string UserId, string FullName, string Email, bool PendingActivation, IReadOnlyList<GardenFarmerParcelDto> Parcels);

public sealed record GardenFarmerParcelDto(int ParcelId, string Name);

/// <summary>A user that could be added to a garden. <see cref="Available"/> is false when they belong elsewhere.</summary>
public sealed record StaffCandidateDto(string UserId, string FullName, string Email, int? CurrentGardenId, string? CurrentGardenName, bool Available);

public sealed record GardenStaffSummaryDto(int GardenId, string GardenName, string? Location, int ManagerCount, int FarmerCount, IReadOnlyList<string> ManagerNames);

public sealed class StaffMemberRequest
{
    [Required, StringLength(450)]
    public string UserId { get; set; } = string.Empty;
}

public sealed class InviteFarmerRequest
{
    [Required, StringLength(200)]
    public string FullName { get; set; } = string.Empty;

    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = string.Empty;
}

/// <summary>Who performs a staff change. Admins act on every garden; FarmManagers only on gardens they manage.</summary>
public sealed record StaffActor(string UserId, string Display, bool IsAdmin, string? IpAddress);

public enum StaffResultStatus { Ok, NotFound, Forbidden, Conflict, Invalid }

public sealed record StaffResult(StaffResultStatus Status, string Message)
{
    public static StaffResult Ok(string message) => new(StaffResultStatus.Ok, message);
    public static StaffResult NotFound(string message = "Không tìm thấy vườn hoặc người dùng.") => new(StaffResultStatus.NotFound, message);
    public static StaffResult Forbidden(string message = "Bạn không có quyền thực hiện thao tác này.") => new(StaffResultStatus.Forbidden, message);
    public static StaffResult Conflict(string message) => new(StaffResultStatus.Conflict, message);
    public static StaffResult Invalid(string message) => new(StaffResultStatus.Invalid, message);
}
