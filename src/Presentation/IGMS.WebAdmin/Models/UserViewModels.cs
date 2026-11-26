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
    [Required(ErrorMessage = "Full Name is required.")]
    [StringLength(200)]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email is required.")]
    [EmailAddress(ErrorMessage = "Invalid email format.")]
    [StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Role is required.")]
    public string Role { get; set; } = string.Empty;

    public int? AssignedGardenId { get; set; }
    public List<int> AssignedGardenIds { get; set; } = new List<int>();
    public int? OriginalAssignedGardenId { get; set; }
    public string? OriginalAssignedGardenName { get; set; }
    public bool ConfirmGardenTransfer { get; set; }

    public List<SelectListItem> Roles { get; set; } = new List<SelectListItem>();
    public List<SelectListItem> Gardens { get; set; } = new List<SelectListItem>();
}

public class EditUserViewModel
{
    public string Id { get; set; } = string.Empty;

    [Required(ErrorMessage = "Full Name is required.")]
    [StringLength(200)]
    public string FullName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty; // Just for display

    [Required(ErrorMessage = "Role is required.")]
    public string Role { get; set; } = string.Empty;

    public bool IsActive { get; set; }

    public int? AssignedGardenId { get; set; }
    public List<int> AssignedGardenIds { get; set; } = new List<int>();
    public int? OriginalAssignedGardenId { get; set; }
    public string? OriginalAssignedGardenName { get; set; }
    public bool ConfirmGardenTransfer { get; set; }

    public List<SelectListItem> Roles { get; set; } = new List<SelectListItem>();
    public List<SelectListItem> Gardens { get; set; } = new List<SelectListItem>();
}
