namespace IGMS.Domain.Ginseng;

/// <summary>Read-only recommendation states for the FarmManager irrigation advisor.</summary>
public enum IrrigationAdviceStatus
{
    Held,
    NoRule,
    UnsupportedMetric,
    RuleDisabled,
    NoData,
    InvalidReading,
    FutureReading,
    StaleReading,
    InvalidThresholds,
    ConsiderIrrigation,
    Monitor,
    SoilMoist
}

/// <summary>
/// Evaluates one current sensor reading against the irrigation rule already selected for its device.
/// This policy never changes a rule or sends an irrigation command.
/// </summary>
public static class IrrigationAdvicePolicy
{
    public static IrrigationAdviceStatus Evaluate(
        bool hasRule,
        bool ruleEnabled,
        string? holdReason,
        double? soilMoisture,
        DateTime? observedAtUtc,
        double? dryThreshold,
        double? wetThreshold,
        DateTime nowUtc,
        TimeSpan maxSampleAge,
        string? sensorMetric = "SoilMoisture")
    {
        if (!string.IsNullOrWhiteSpace(holdReason)) return IrrigationAdviceStatus.Held;
        if (!hasRule) return IrrigationAdviceStatus.NoRule;
        if (!string.Equals(sensorMetric, "SoilMoisture", StringComparison.OrdinalIgnoreCase))
            return IrrigationAdviceStatus.UnsupportedMetric;
        if (!ruleEnabled) return IrrigationAdviceStatus.RuleDisabled;
        if (!soilMoisture.HasValue || !observedAtUtc.HasValue) return IrrigationAdviceStatus.NoData;
        if (!double.IsFinite(soilMoisture.Value) || soilMoisture.Value is < 0 or > 100)
            return IrrigationAdviceStatus.InvalidReading;
        if (!dryThreshold.HasValue || !wetThreshold.HasValue ||
            !double.IsFinite(dryThreshold.Value) || !double.IsFinite(wetThreshold.Value) ||
            dryThreshold.Value is < 0 or > 100 || wetThreshold.Value is < 0 or > 100 ||
            dryThreshold.Value >= wetThreshold.Value)
            return IrrigationAdviceStatus.InvalidThresholds;

        var now = AsUtc(nowUtc);
        var observed = AsUtc(observedAtUtc.Value);
        var age = now - observed;
        if (age < TimeSpan.Zero) return IrrigationAdviceStatus.FutureReading;
        if (age > maxSampleAge) return IrrigationAdviceStatus.StaleReading;

        if (soilMoisture.Value < dryThreshold.Value) return IrrigationAdviceStatus.ConsiderIrrigation;
        if (soilMoisture.Value >= wetThreshold.Value) return IrrigationAdviceStatus.SoilMoist;
        return IrrigationAdviceStatus.Monitor;
    }

    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}
