using System.Globalization;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Devices.Sensors;

namespace IGMS.MobileApp.Services;

/// <summary>
/// Garden coordinates on the phone: validation (same rules as the WebApi), GPS, address lookup and Google Maps links.
/// Opening Google Maps uses public Maps URLs, so it needs no API key.
/// </summary>
public static class GardenLocationHelper
{
    // Must match GardenLocationRules in IGMS.Application.
    private const double MinLatitude = 8.0;
    private const double MaxLatitude = 23.5;
    private const double MinLongitude = 102.0;
    private const double MaxLongitude = 110.5;

    public static string Format(double value) => value.ToString("0.000000", CultureInfo.InvariantCulture);

    public static string? Format(double? latitude, double? longitude) =>
        latitude.HasValue && longitude.HasValue ? $"{Format(latitude.Value)}, {Format(longitude.Value)}" : null;

    /// <summary>Accepts "15.0624" and "15,0624". Empty text means "no value".</summary>
    public static bool TryParseCoordinate(string? text, out double? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        var normalized = text.Trim().Replace(',', '.');
        if (!double.TryParse(normalized, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed)
            || double.IsNaN(parsed) || double.IsInfinity(parsed))
            return false;
        value = Math.Round(parsed, 7);
        return true;
    }

    public static string? Validate(double? latitude, double? longitude)
    {
        if (latitude.HasValue != longitude.HasValue)
            return "Cần nhập đủ cả vĩ độ và kinh độ, hoặc bỏ trống cả hai.";
        if (!latitude.HasValue || !longitude.HasValue)
            return null;
        if (latitude.Value is < -90 or > 90)
            return "Vĩ độ phải nằm trong khoảng -90 đến 90.";
        if (longitude.Value is < -180 or > 180)
            return "Kinh độ phải nằm trong khoảng -180 đến 180.";
        if (latitude.Value is < MinLatitude or > MaxLatitude || longitude.Value is < MinLongitude or > MaxLongitude)
            return "Tọa độ nằm ngoài lãnh thổ Việt Nam. Hãy kiểm tra lại (có thể đã đảo ngược vĩ độ và kinh độ).";
        return null;
    }

    public static Uri? SearchUri(double? latitude, double? longitude, string? address)
    {
        var query = ToQuery(latitude, longitude, address);
        return query == null ? null : new Uri($"https://www.google.com/maps/search/?api=1&query={Uri.EscapeDataString(query)}");
    }

    /// <summary>Directions from the phone's current position (origin omitted) to the garden.</summary>
    public static Uri? DirectionsUri(double? latitude, double? longitude, string? address)
    {
        var destination = ToQuery(latitude, longitude, address);
        return destination == null
            ? null
            : new Uri($"https://www.google.com/maps/dir/?api=1&destination={Uri.EscapeDataString(destination)}&travelmode=driving");
    }

    /// <summary>Opens the Google Maps app when installed, otherwise the browser.</summary>
    public static Task<bool> OpenAsync(Uri uri) => Launcher.Default.OpenAsync(uri);

    /// <summary>Reads the phone GPS. Returns null with a Vietnamese message when it cannot.</summary>
    public static async Task<(Location? Location, string? Error)> GetCurrentLocationAsync()
    {
        try
        {
            var permission = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
            if (permission != PermissionStatus.Granted)
                permission = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
            if (permission != PermissionStatus.Granted)
                return (null, "Ứng dụng chưa được cấp quyền vị trí. Hãy cho phép trong Cài đặt rồi thử lại.");

            var location = await Geolocation.Default.GetLocationAsync(
                new GeolocationRequest(GeolocationAccuracy.Best, TimeSpan.FromSeconds(15)));
            return location == null
                ? (null, "Không xác định được vị trí hiện tại. Hãy bật GPS và thử lại ở nơi thoáng.")
                : (location, null);
        }
        catch (FeatureNotEnabledException)
        {
            return (null, "GPS đang tắt. Hãy bật dịch vụ vị trí trên điện thoại.");
        }
        catch (FeatureNotSupportedException)
        {
            return (null, "Thiết bị không hỗ trợ lấy vị trí.");
        }
        catch (PermissionException)
        {
            return (null, "Ứng dụng chưa được cấp quyền vị trí.");
        }
        catch (Exception ex)
        {
            return (null, $"Không lấy được vị trí: {ex.Message}");
        }
    }

    /// <summary>Address text for a point, using the phone's built-in geocoder (no API key needed).</summary>
    public static async Task<string?> ReverseGeocodeAsync(double latitude, double longitude)
    {
        try
        {
            var placemark = (await Geocoding.Default.GetPlacemarksAsync(latitude, longitude))?.FirstOrDefault();
            if (placemark == null) return null;
            var parts = new[] { placemark.Thoroughfare, placemark.SubLocality, placemark.Locality, placemark.SubAdminArea, placemark.AdminArea }
                .Where(part => !string.IsNullOrWhiteSpace(part))
                .Select(part => part!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            return parts.Count == 0 ? null : string.Join(", ", parts);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Checks that an address exists in Vietnam using the phone's geocoder.
    /// The result is usually the centre of the commune, not the garden itself.
    /// </summary>
    public static async Task<(Location? Location, string? Error)> GeocodeAddressAsync(string address)
    {
        try
        {
            var query = address.Contains("Việt Nam", StringComparison.OrdinalIgnoreCase) || address.Contains("Vietnam", StringComparison.OrdinalIgnoreCase)
                ? address
                : $"{address}, Việt Nam";
            var locations = await Geocoding.Default.GetLocationsAsync(query);
            var match = locations?.FirstOrDefault(location => Validate(location.Latitude, location.Longitude) == null);
            return match == null
                ? (null, "Không tìm thấy địa chỉ này ở Việt Nam. Hãy sửa lại (ví dụ: “Xã Trà Linh, Đà Nẵng”) hoặc lấy vị trí hiện tại tại vườn.")
                : (match, null);
        }
        catch (FeatureNotSupportedException)
        {
            return (null, "Điện thoại không hỗ trợ tra địa chỉ (thiếu dịch vụ bản đồ).");
        }
        catch (Exception ex)
        {
            return (null, $"Không kiểm tra được địa chỉ: {ex.Message}");
        }
    }

    private static string? ToQuery(double? latitude, double? longitude, string? address)
    {
        if (latitude.HasValue && longitude.HasValue)
            return $"{Format(latitude.Value)},{Format(longitude.Value)}";
        return string.IsNullOrWhiteSpace(address) ? null : address.Trim();
    }
}
