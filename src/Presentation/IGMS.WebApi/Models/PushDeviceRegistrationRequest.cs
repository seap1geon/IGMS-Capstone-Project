using System.ComponentModel.DataAnnotations;

namespace IGMS.WebApi.Models;

public sealed class PushDeviceRegistrationRequest
{
    [Required]
    [StringLength(16)]
    public string Platform { get; set; } = string.Empty;

    [Required]
    [StringLength(4000)]
    public string PushToken { get; set; } = string.Empty;
}
