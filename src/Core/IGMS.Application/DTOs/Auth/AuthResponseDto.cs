namespace IGMS.Application.DTOs.Auth;

/// <summary>
/// Response DTO returned after successful authentication.
/// Contains JWT access token and refresh token for token renewal.
/// </summary>
public class AuthResponseDto
{
    public string AccessToken { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
    public DateTime AccessTokenExpiration { get; set; }
    public UserInfoDto User { get; set; } = null!;
}

/// <summary>
/// Basic user info returned alongside auth tokens.
/// </summary>
public class UserInfoDto
{
    public string Id { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public IList<string> Roles { get; set; } = new List<string>();
    public int? AssignedGardenId { get; set; }
}
