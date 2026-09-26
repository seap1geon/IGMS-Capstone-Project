using System.ComponentModel.DataAnnotations;

namespace IGMS.WebAdmin.Models;

/// <summary>
/// ViewModel for the Login page form binding.
/// </summary>
public class LoginViewModel
{
    [Required(ErrorMessage = "Email is required.")]
    [EmailAddress(ErrorMessage = "Invalid email format.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    public bool RememberMe { get; set; }

    /// <summary>
    /// URL to redirect after successful login.
    /// </summary>
    public string? ReturnUrl { get; set; }
}
