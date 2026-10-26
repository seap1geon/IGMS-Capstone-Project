using System.ComponentModel.DataAnnotations;

namespace IGMS.WebAdmin.Models;

public class ActivateAccountViewModel
{
    [Required] public string UserId { get; set; } = string.Empty;
    [Required, StringLength(128)] public string Token { get; set; } = string.Empty;
    [Required(ErrorMessage = "Vui lòng nhập mật khẩu."), DataType(DataType.Password)]
    [StringLength(100, MinimumLength = 6, ErrorMessage = "Mật khẩu phải có từ 6 đến 100 ký tự.")]
    public string Password { get; set; } = string.Empty;
    [Required(ErrorMessage = "Vui lòng xác nhận mật khẩu."), DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessage = "Mật khẩu xác nhận không khớp.")]
    public string ConfirmPassword { get; set; } = string.Empty;
    public bool InvalidLink { get; set; }
}
