namespace IGMS.Domain.Entities;

public static class DemoDevice
{
    public const string CodePrefix = "SIM-";
    public const string DeviceType = "Cảm biến giả lập";
    public const string DataSource = "Simulator";

    public static string Code(int gardenId, int parcelId) => $"SIM-{gardenId}-{parcelId}";

    public static bool IsDemo(string? code) => code?.StartsWith(CodePrefix, StringComparison.OrdinalIgnoreCase) == true;
}
