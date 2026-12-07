using System.Globalization;
using System.Text.RegularExpressions;

namespace IGMS.MobileApp.Services;

/// <summary>Vietnamese display translations for alert values returned by the API.</summary>
public static partial class AlertLocalization
{
    private static readonly IReadOnlyDictionary<string, string> Titles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["DeviceOffline"] = "Thiết bị mất kết nối",
        ["SoilMoistureLow"] = "Độ ẩm đất thấp",
        ["SoilMoistureHigh"] = "Độ ẩm đất quá cao",
        ["AirTemperatureLow"] = "Nhiệt độ không khí thấp",
        ["AirTemperatureHigh"] = "Nhiệt độ không khí quá cao",
        ["AirHumidityLow"] = "Độ ẩm không khí thấp",
        ["AirHumidityHigh"] = "Độ ẩm không khí quá cao",
        ["LightLow"] = "Cường độ ánh sáng thấp",
        ["LightHigh"] = "Cường độ ánh sáng quá cao",
        ["BatteryLow"] = "Dung lượng pin thiết bị yếu",
        ["RssiWeak"] = "Tín hiệu sóng vô tuyến yếu",
        ["DiseaseRecorded"] = "Ghi nhận bệnh hại mới",
        ["DiseaseResolved"] = "Đã xử lý bệnh hại"
    };

    public static string TranslateTitle(string? alertType) =>
        !string.IsNullOrWhiteSpace(alertType) && Titles.TryGetValue(alertType, out var title)
            ? title
            : string.IsNullOrWhiteSpace(alertType) ? "Cảnh báo hệ thống" : alertType;

    public static string TranslateSeverity(string? severity) => severity?.Trim().ToLowerInvariant() switch
    {
        "critical" or "danger" or "high" => "Nguy cấp",
        "warning" or "medium" => "Cảnh báo",
        _ => "Thông tin"
    };

    public static string TranslateMessage(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return string.Empty;

        var translated = message.Replace(
            "Device has not sent any telemetry for more than 15 minutes.",
            "Thiết bị không gửi tín hiệu quan trắc trong hơn 15 phút qua.",
            StringComparison.OrdinalIgnoreCase);

        translated = DeviceOfflinePattern().Replace(translated, match =>
        {
            var minutes = match.Groups[1].Value;
            return $"Thiết bị không gửi tín hiệu đo trong hơn {minutes} phút.";
        });

        translated = translated
            .Replace("Soil moisture is below the irrigation threshold:", "Độ ẩm đất thấp hơn ngưỡng tưới:", StringComparison.OrdinalIgnoreCase)
            .Replace("Soil moisture is above the safe range:", "Độ ẩm đất vượt ngưỡng an toàn:", StringComparison.OrdinalIgnoreCase)
            .Replace("Air temperature is above the safe range:", "Nhiệt độ không khí cao hơn ngưỡng an toàn:", StringComparison.OrdinalIgnoreCase)
            .Replace("Air temperature is below the safe range:", "Nhiệt độ không khí thấp hơn ngưỡng an toàn:", StringComparison.OrdinalIgnoreCase)
            .Replace("Relative humidity is below the safe range:", "Độ ẩm không khí thấp hơn ngưỡng an toàn:", StringComparison.OrdinalIgnoreCase)
            .Replace("Relative humidity is above the safe range:", "Độ ẩm không khí cao hơn ngưỡng an toàn:", StringComparison.OrdinalIgnoreCase)
            .Replace("Canopy light is below the safe range:", "Cường độ ánh sáng thấp hơn ngưỡng an toàn:", StringComparison.OrdinalIgnoreCase)
            .Replace("Canopy light is above the safe range:", "Cường độ ánh sáng cao hơn ngưỡng an toàn:", StringComparison.OrdinalIgnoreCase)
            .Replace("Device battery is low:", "Dung lượng pin thiết bị thấp:", StringComparison.OrdinalIgnoreCase)
            .Replace("Device radio signal is weak:", "Tín hiệu sóng vô tuyến yếu:", StringComparison.OrdinalIgnoreCase)
            .Replace("Warning threshold:", "Ngưỡng cảnh báo:", StringComparison.OrdinalIgnoreCase)
            .Replace("critical threshold:", "ngưỡng nguy cấp:", StringComparison.OrdinalIgnoreCase)
            .Trim();

        translated = LastReadingPattern().Replace(translated, match =>
        {
            var rawTimestamp = match.Groups[1].Value.Trim().TrimEnd('.');
            if (!DateTime.TryParse(rawTimestamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var timestamp))
                return string.Empty;

            return $"Lần ghi nhận gần nhất: {timestamp.ToLocalTime():dd/MM/yyyy HH:mm}.";
        });

        translated = AutoResolvedPattern().Replace(translated, string.Empty).Trim();
        translated = Regex.Replace(translated, @";\s*$", string.Empty).Trim();
        return translated;
    }

    [GeneratedRegex(@"Device has not sent (?:any )?telemetry for more than (\d+) minutes\.?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DeviceOfflinePattern();

    [GeneratedRegex(@"Last reading:\s*([^\s]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LastReadingPattern();

    [GeneratedRegex(@"\[(?:Tự động đóng|Tự động giải tỏa).*?\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AutoResolvedPattern();
}
