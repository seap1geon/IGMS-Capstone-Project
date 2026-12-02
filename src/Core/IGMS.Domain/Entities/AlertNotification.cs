namespace IGMS.Domain.Entities;

public sealed class AlertNotification
{
    public string UserId { get; set; } = string.Empty;
    public long AlertLogId { get; set; }
    public DateTime? ReadAt { get; set; }

    public ApplicationUser User { get; set; } = null!;
    public AlertLog Alert { get; set; } = null!;
}
