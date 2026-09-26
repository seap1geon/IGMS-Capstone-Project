namespace IGMS.Application.DTOs.Auth;

/// <summary>
/// Request DTO for registering a new user.
/// Only SystemAdmin or FarmManager can create new accounts.
/// </summary>
public class RegisterUserDto
{
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;

    /// <summary>
    /// Role to assign: "SystemAdmin", "FarmManager", or "Farmer".
    /// </summary>
    public string Role { get; set; } = "Farmer";

    /// <summary>
    /// Optional garden assignment for FarmManager/Farmer.
    /// </summary>
    public int? AssignedGardenId { get; set; }
}
