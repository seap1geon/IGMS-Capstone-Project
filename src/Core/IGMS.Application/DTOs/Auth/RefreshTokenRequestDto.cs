namespace IGMS.Application.DTOs.Auth;

/// <summary>
/// Request DTO for refreshing an expired access token.
/// </summary>
public class RefreshTokenRequestDto
{
    public string AccessToken { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
}
