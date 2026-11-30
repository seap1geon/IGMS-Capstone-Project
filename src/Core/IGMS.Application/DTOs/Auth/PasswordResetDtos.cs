using System.ComponentModel.DataAnnotations;

namespace IGMS.Application.DTOs.Auth;

/// <summary>
/// Request DTO for requesting a password reset email.
/// </summary>
public class ForgotPasswordRequestDto
{
    [Required(ErrorMessage = "Vui lòng nhập email.")]
    [EmailAddress(ErrorMessage = "Định dạng email không hợp lệ.")]
    public string Email { get; set; } = string.Empty;
}

/// <summary>
/// Request DTO for resetting password with a token.
/// </summary>
public class ResetPasswordRequestDto
{
    [Required(ErrorMessage = "Vui lòng nhập email.")]
    [EmailAddress(ErrorMessage = "Định dạng email không hợp lệ.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập mã xác nhận.")]
    public string Token { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập mật khẩu mới.")]
    [MinLength(6, ErrorMessage = "Mật khẩu phải có ít nhất 6 ký tự.")]
    public string NewPassword { get; set; } = string.Empty;
}
