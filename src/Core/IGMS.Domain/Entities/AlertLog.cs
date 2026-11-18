using IGMS.Domain.Common;

namespace IGMS.Domain.Entities;

/// <summary>
/// Records an alert triggered when sensor values breach defined thresholds.
/// </summary>
public class AlertLog : BaseEntity
{
    public long Id { get; set; }
    public string? DeviceId { get; set; }
    public int? ClimateProfileId { get; set; }
    public DateTime? RecoveredAt { get; set; }
    public int GardenId { get; set; }
    public int? ParcelId { get; set; }
    public string AlertType { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string Severity { get; set; } = "Warning"; // Warning, Critical, Info
    public bool IsAcknowledged { get; set; } = false;
    public DateTime? AcknowledgedAt { get; set; }
    /// <summary>Identity user that acknowledged this alert, retained for traceability.</summary>
    public string? AcknowledgedByUserId { get; set; }
    public DateTime TriggeredAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    public Garden Garden { get; set; } = null!;
}
