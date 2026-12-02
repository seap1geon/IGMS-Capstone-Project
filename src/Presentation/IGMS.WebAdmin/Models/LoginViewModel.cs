using System.ComponentModel.DataAnnotations;

namespace IGMS.WebAdmin.Models;

/// <summary>
/// ViewModel for the Login page form binding.
/// </summary>
public class LoginViewModel
{
    [Required(ErrorMessage = "Vui lòng nhập email.")]
    [EmailAddress(ErrorMessage = "Định dạng email không hợp lệ.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập mật khẩu.")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    public bool RememberMe { get; set; }

    /// <summary>
    /// URL to redirect after successful login.
    /// </summary>
    public string? ReturnUrl { get; set; }
}

/// <summary>
/// ViewModel for Two-Factor Authentication during login.
/// </summary>
public class LoginWith2faViewModel
{
    [Required(ErrorMessage = "Vui lòng nhập mã xác thực.")]
    [StringLength(7, ErrorMessage = "{0} phải có độ dài từ {2} đến {1} ký tự.", MinimumLength = 6)]
    [DataType(DataType.Text)]
    [Display(Name = "Mã xác thực")]
    public string TwoFactorCode { get; set; } = string.Empty;

    [Display(Name = "Ghi nhớ thiết bị này")]
    public bool RememberMachine { get; set; }

    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }
}

/// <summary>
/// ViewModel for requesting a password reset email.
/// </summary>
public class ForgotPasswordViewModel
{
    [Required(ErrorMessage = "Vui lòng nhập địa chỉ Email.")]
    [EmailAddress(ErrorMessage = "Định dạng Email không hợp lệ.")]
    [Display(Name = "Địa chỉ Email")]
    public string Email { get; set; } = string.Empty;
}

/// <summary>
/// ViewModel for resetting password with token.
/// </summary>
public class ResetPasswordViewModel
{
    [Required]
    public string Token { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập Email.")]
    [EmailAddress(ErrorMessage = "Định dạng Email không hợp lệ.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập mật khẩu mới.")]
    [StringLength(100, ErrorMessage = "{0} phải có ít nhất {2} ký tự.", MinimumLength = 6)]
    [DataType(DataType.Password)]
    [Display(Name = "Mật khẩu mới")]
    public string Password { get; set; } = string.Empty;

    [DataType(DataType.Password)]
    [Display(Name = "Xác nhận mật khẩu")]
    [Compare("Password", ErrorMessage = "Mật khẩu xác nhận không khớp.")]
    public string ConfirmPassword { get; set; } = string.Empty;
}


