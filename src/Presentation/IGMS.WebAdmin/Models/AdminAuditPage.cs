using IGMS.Domain.Entities;
namespace IGMS.WebAdmin.Models;
public class AdminAuditPage
{
    public List<AdminAuditLog> Logs { get; set; } = new();
    public string? Query { get; set; }
    public string? ActionFilter { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public int Page { get; set; }
    public int TotalPages { get; set; }
    public int Total { get; set; }
}
