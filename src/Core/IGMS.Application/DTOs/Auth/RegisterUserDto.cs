using System.ComponentModel.DataAnnotations;

namespace IGMS.Application.DTOs.Auth;

/// <summary>
/// Request DTO for registering a new user.
/// Only SystemAdmin can invite new accounts. The recipient chooses their password.
/// </summary>
public class RegisterUserDto
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = string.Empty;
    [Required, StringLength(200)]
    public string FullName { get; set; } = string.Empty;

    /// <summary>
    /// Role to assign: "SystemAdmin", "FarmManager", or "Farmer".
    /// </summary>
    [Required]
    public string Role { get; set; } = "Farmer";

    /// <summary>
    /// Optional garden assignment for FarmManager/Farmer.
    /// </summary>
    public int? AssignedGardenId { get; set; }
}
