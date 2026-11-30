using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IGMS.WebAdmin.Models;

public class UserListViewModel
{
    public string Id { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public bool RequiresAccountActivation { get; set; }
    public bool IsActive { get; set; }
    public int? AssignedGardenId { get; set; }
    public List<int> AssignedGardenIds { get; set; } = new List<int>();
    public string? AssignedGardenName { get; set; }
}

public class CreateUserViewModel
{
    [Required(ErrorMessage = "Vui lòng nhập họ và tên.")]
    [StringLength(200)]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập email.")]
    [EmailAddress(ErrorMessage = "Định dạng email không hợp lệ.")]
    [StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng chọn vai trò.")]
    public string Role { get; set; } = string.Empty;

    public int? AssignedGardenId { get; set; }
    public List<int> AssignedGardenIds { get; set; } = new List<int>();
    public int? OriginalAssignedGardenId { get; set; }
    public string? OriginalAssignedGardenName { get; set; }
    public bool ConfirmGardenTransfer { get; set; }

    public List<SelectListItem> Roles { get; set; } = new List<SelectListItem>();
    public List<SelectListItem> Gardens { get; set; } = new List<SelectListItem>();
    /// <summary>Danh sách vườn cho ô chọn có tìm kiếm (tên, địa điểm, số lô, quản lý khác).</summary>
    public List<GardenPickerOption> GardenOptions { get; set; } = new List<GardenPickerOption>();
}

public class EditUserViewModel
{
    public string Id { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập họ và tên.")]
    [StringLength(200)]
    public string FullName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty; // Just for display

    [Required(ErrorMessage = "Vui lòng chọn vai trò.")]
    public string Role { get; set; } = string.Empty;

    public bool IsActive { get; set; }

    public int? AssignedGardenId { get; set; }
    public List<int> AssignedGardenIds { get; set; } = new List<int>();
    public int? OriginalAssignedGardenId { get; set; }
    public string? OriginalAssignedGardenName { get; set; }
    public bool ConfirmGardenTransfer { get; set; }

    public List<SelectListItem> Roles { get; set; } = new List<SelectListItem>();
    public List<SelectListItem> Gardens { get; set; } = new List<SelectListItem>();
    /// <summary>Danh sách vườn cho ô chọn có tìm kiếm (tên, địa điểm, số lô, quản lý khác).</summary>
    public List<GardenPickerOption> GardenOptions { get; set; } = new List<GardenPickerOption>();
}

/// <summary>Một vườn trong ô "Phân công vườn" của form tài khoản.</summary>
/// <param name="Managers">Tên các quản lý khác đang được phân công vườn này (không gồm người đang sửa).</param>
public sealed record GardenPickerOption(int Id, string Name, string? Location, int ParcelCount, IReadOnlyList<string> Managers);
