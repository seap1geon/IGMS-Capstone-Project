namespace IGMS.MobileApp.Models;

public sealed class TelemetryReading
{
    public string DeviceId { get; set; } = string.Empty;
    public int GardenId { get; set; }
    public DateTime Timestamp { get; set; }
    public double SoilMoisture { get; set; }
    public double AirTemp { get; set; }
    public double AirHumidity { get; set; }
    public double LightLux { get; set; }
    public int BatteryPct { get; set; }
    public int RssiDbm { get; set; }
}
