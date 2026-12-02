using System.Text.Json.Serialization;

namespace IGMS.Application.DTOs;

/// <summary>
/// DTO for irrigation actuator commands sent to ESP32 devices.
/// Topic: igms/actuator/{garden_id}/{device_id}/command
/// </summary>
public class IrrigationCommandDto
{
    [JsonPropertyName("command_id")]
    public string CommandId { get; set; } = string.Empty;

    [JsonPropertyName("relay_id")]
    public int RelayId { get; set; }

    [JsonPropertyName("action")]
    public string Action { get; set; } = string.Empty; // ON, OFF

    [JsonPropertyName("duration_sec")]
    public int DurationSec { get; set; }
}

/// <summary>
/// Builds MQTT device configuration payloads while preserving each device's light automation settings.
/// </summary>
public static class DeviceConfigPayloads
{
    public const double DefaultLightThresholdLow = 200.0;
    public const double DefaultLightThresholdHigh = 500.0;

    public static (double Low, double High) NormalizeLightThresholds(double low, double high)
    {
        var validLow = double.IsFinite(low) && low >= 10 && low <= 100000 ? low : DefaultLightThresholdLow;
        var validHigh = double.IsFinite(high) && high > validLow && high <= 100000
            ? high
            : Math.Max(DefaultLightThresholdHigh, validLow + 100.0);
        return (validLow, validHigh);
    }

    public static object ForLightThreshold(double low, double high, bool isAutoLight, DateTime utcNow)
    {
        var (validLow, validHigh) = NormalizeLightThresholds(low, high);
        return new
        {
            light_threshold_low = validLow,
            light_threshold_high = validHigh,
            is_auto_light = isAutoLight,
            updated_at = utcNow.ToString("o")
        };
    }

    public static object ForRule(
        int ruleId, string deviceCode, double dryThreshold, double wetThreshold,
        int pumpDurationSeconds, int cooldownSeconds, bool isAuto,
        double lightLow, double lightHigh, bool isAutoLight, DateTime? utcNow = null)
    {
        var (validLow, validHigh) = NormalizeLightThresholds(lightLow, lightHigh);
        return new
        {
            rule_id = ruleId,
            device_id = deviceCode,
            dry_threshold = dryThreshold,
            wet_threshold = wetThreshold,
            pump_time_sec = pumpDurationSeconds,
            cooldown_sec = cooldownSeconds,
            is_auto = isAuto,
            light_threshold_low = validLow,
            light_threshold_high = validHigh,
            is_auto_light = isAutoLight,
            updated_at = (utcNow ?? DateTime.UtcNow).ToString("o")
        };
    }
}
