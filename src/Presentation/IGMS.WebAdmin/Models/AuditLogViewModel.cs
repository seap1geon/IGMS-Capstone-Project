namespace IGMS.WebAdmin.Models;

public class AuditLogViewModel
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public DateTime Timestamp { get; set; }
    public string Action { get; set; } = string.Empty; // e.g., "CREATE", "DELETE", "UPDATE", "WARN"
    public string Actor { get; set; } = string.Empty; // Who performed it
    public string Description { get; set; } = string.Empty;
    public string IpAddress { get; set; } = "127.0.0.1";
}
