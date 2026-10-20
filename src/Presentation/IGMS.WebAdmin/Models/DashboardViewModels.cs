namespace IGMS.WebAdmin.Models;
public class DashboardViewModel
{
    public int TotalUsers { get; set; }
    public int ActiveUsers { get; set; }
    public int TotalGardens { get; set; }
    public int TotalDevices { get; set; }
    public int OnlineDevices { get; set; }
    public int PendingDevices { get; set; }
    public int OfflineDevices { get; set; }
    public int DisabledDevices { get; set; }
    public List<DeviceListViewModel> AttentionDevices { get; set; } = new();
}
