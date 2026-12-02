using System.ComponentModel.DataAnnotations;

namespace IGMS.Application.DTOs.Auth;

public sealed class LogoutRequestDto
{
    [Required]
    public string RefreshToken { get; set; } = string.Empty;
}
