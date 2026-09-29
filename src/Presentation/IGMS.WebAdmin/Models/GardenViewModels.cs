using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IGMS.WebAdmin.Models;

public class GardenListViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public double AreaSquareMeters { get; set; }
    public int ParcelsCount { get; set; }
    public string? ManagerName { get; set; }
}

public class GardenCreateViewModel
{
    [Required(ErrorMessage = "Tên vườn là bắt buộc.")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vị trí là bắt buộc.")]
    public string Location { get; set; } = string.Empty;

    [Required(ErrorMessage = "Diện tích là bắt buộc.")]
    [Range(0, 1000000, ErrorMessage = "Diện tích không hợp lệ.")]
    public double AreaSquareMeters { get; set; }

    [Required(ErrorMessage = "Phải chỉ định FarmManager.")]
    public string ManagerId { get; set; } = string.Empty;

    public List<SelectListItem> AvailableManagers { get; set; } = new List<SelectListItem>();
}

public class GardenEditViewModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Tên vườn là bắt buộc.")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vị trí là bắt buộc.")]
    public string Location { get; set; } = string.Empty;

    [Required(ErrorMessage = "Diện tích là bắt buộc.")]
    [Range(0, 1000000, ErrorMessage = "Diện tích không hợp lệ.")]
    public double AreaSquareMeters { get; set; }

    [Required(ErrorMessage = "Phải chỉ định FarmManager.")]
    public string ManagerId { get; set; } = string.Empty;

    public List<SelectListItem> AvailableManagers { get; set; } = new List<SelectListItem>();
}
