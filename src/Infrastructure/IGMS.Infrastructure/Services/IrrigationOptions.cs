namespace IGMS.Infrastructure.Services;

public sealed class IrrigationOptions
{
    // Enable only after the hardware owner verifies local valve auto-stop while offline.
    public bool AllowStartCommands { get; set; } = true;
    public int MaxDurationSeconds { get; set; } = 2700;
    public int AckTimeoutSeconds { get; set; } = 30;
}
