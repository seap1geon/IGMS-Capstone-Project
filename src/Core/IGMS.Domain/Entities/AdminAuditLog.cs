namespace IGMS.Domain.Entities;
public class AdminAuditLog
{
    public long Id { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string Action { get; set; } = "";
    public string Actor { get; set; } = "";
    public string Description { get; set; } = "";
    public string IpAddress { get; set; } = "";
}
