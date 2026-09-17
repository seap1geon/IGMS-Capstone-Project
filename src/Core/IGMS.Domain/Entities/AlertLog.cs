using IGMS.Domain.Common;

namespace IGMS.Domain.Entities;

/// <summary>
/// Records an alert triggered when sensor values breach defined thresholds.
/// </summary>
public class AlertLog : BaseEntity
{
    public long Id { get; set; }
    public string? DeviceId { get; set; }
    public int GardenId { get; set; }
    public string AlertType { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string Severity { get; set; } = "Warning"; // Warning, Critical, Info
    public bool IsAcknowledged { get; set; } = false;
    public DateTime? AcknowledgedAt { get; set; }
    public DateTime TriggeredAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    public Garden Garden { get; set; } = null!;
}
