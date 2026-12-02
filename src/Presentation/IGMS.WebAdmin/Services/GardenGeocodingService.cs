using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace IGMS.WebAdmin.Services;

/// <summary>How precisely a geocoding result matches: a house number, a street, a hamlet, a commune/ward or only a province.</summary>
public static class GardenMatchLevel
{
    public const string House = "house";
    public const string Street = "street";
    public const string Hamlet = "hamlet";
    public const string Commune = "commune";
    public const string Province = "province";
}

public sealed record GardenGeocodeResult(double Latitude, double Longitude, string Address, string MatchLevel)
{
    public bool Approximate => MatchLevel != GardenMatchLevel.House;
}

public sealed record GardenReverseResult(string Address, bool HasHouseNumber);

/// <summary>
/// Server-side address lookup for the garden form, with no API key: OpenStreetMap Nominatim.
/// Follows the Nominatim usage policy: requests only on user actions, at most one per second,
/// an identifying User-Agent, and cached results. Data © OpenStreetMap contributors (ODbL).
/// OSM in Vietnam has few house numbers and hamlet names, so results often match only a street or a commune;
/// the match level tells the form how far the typed address was found.
/// </summary>
public sealed partial class GardenGeocodingService(HttpClient httpClient, ILogger<GardenGeocodingService> logger)
{
    private static readonly ConcurrentDictionary<string, (DateTime StoredAt, string? Json)> Cache = new();
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromHours(24);
    private static DateTime _lastRequestAt = DateTime.MinValue;

    private static readonly HashSet<string> HamletTypes = new(StringComparer.OrdinalIgnoreCase)
        { "hamlet", "isolated_dwelling", "neighbourhood", "quarter", "croft", "farm", "residential", "allotments" };
    private static readonly HashSet<string> CommuneTypes = new(StringComparer.OrdinalIgnoreCase)
        { "village", "suburb", "town", "municipality", "city_district", "borough", "administrative" };
    private static readonly HashSet<string> ProvinceTypes = new(StringComparer.OrdinalIgnoreCase)
        { "city", "state", "province", "county", "district", "region", "country" };

    /// <summary>Up to <paramref name="limit"/> matches in Vietnam, best first. Empty when nothing matches.</summary>
    public async Task<IReadOnlyList<GardenGeocodeResult>> SearchAsync(string address, int limit, CancellationToken cancellationToken)
    {
        limit = Math.Clamp(limit, 1, 5);
        var query = $"search?format=jsonv2&addressdetails=1&countrycodes=vn&limit={limit}&accept-language=vi&q={Uri.EscapeDataString(address.Trim())}";
        var json = await GetAsync(query, cancellationToken);
        var results = new List<GardenGeocodeResult>();
        if (json == null) return results;

        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array) return results;

        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (!TryReadCoordinate(item, "lat", out var latitude) || !TryReadCoordinate(item, "lon", out var longitude))
                continue;
            var displayName = item.TryGetProperty("display_name", out var name) ? name.GetString() : null;
            var cleaned = CleanAddress(displayName) ?? address.Trim();
            if (results.Any(existing => existing.Address == cleaned)) continue;
            results.Add(new GardenGeocodeResult(latitude, longitude, cleaned, ReadMatchLevel(item)));
        }
        return results;
    }

    /// <summary>The address at a point (building level when OSM has it). Null when the point has no address.</summary>
    public async Task<GardenReverseResult?> ReverseAsync(double latitude, double longitude, CancellationToken cancellationToken)
    {
        var lat = latitude.ToString("0.######", CultureInfo.InvariantCulture);
        var lng = longitude.ToString("0.######", CultureInfo.InvariantCulture);
        var json = await GetAsync($"reverse?format=jsonv2&addressdetails=1&zoom=18&accept-language=vi&lat={lat}&lon={lng}", cancellationToken);
        if (json == null) return null;

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("display_name", out var name))
            return null;
        var address = CleanAddress(name.GetString());
        return address == null ? null : new GardenReverseResult(address, HasHouseNumber(root));
    }

    private static string ReadMatchLevel(JsonElement item)
    {
        if (HasHouseNumber(item)) return GardenMatchLevel.House;

        var placeRank = item.TryGetProperty("place_rank", out var rank) && rank.TryGetInt32(out var parsedRank) ? parsedRank : 0;
        var addressType = item.TryGetProperty("addresstype", out var type) ? type.GetString() ?? string.Empty : string.Empty;

        if (placeRank >= 26) return GardenMatchLevel.Street;
        if (HamletTypes.Contains(addressType)) return GardenMatchLevel.Hamlet;
        if (CommuneTypes.Contains(addressType)) return GardenMatchLevel.Commune;
        if (ProvinceTypes.Contains(addressType)) return GardenMatchLevel.Province;
        return placeRank >= 21 ? GardenMatchLevel.Hamlet : placeRank >= 13 ? GardenMatchLevel.Commune : GardenMatchLevel.Province;
    }

    private static bool HasHouseNumber(JsonElement item) =>
        item.TryGetProperty("address", out var address)
        && address.ValueKind == JsonValueKind.Object
        && address.TryGetProperty("house_number", out var number)
        && !string.IsNullOrWhiteSpace(number.GetString());

    private async Task<string?> GetAsync(string relativeUrl, CancellationToken cancellationToken)
    {
        if (Cache.TryGetValue(relativeUrl, out var cached) && DateTime.UtcNow - cached.StoredAt < CacheLifetime)
            return cached.Json;

        await Gate.WaitAsync(cancellationToken);
        try
        {
            var wait = _lastRequestAt.AddSeconds(1.1) - DateTime.UtcNow;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, cancellationToken);
            _lastRequestAt = DateTime.UtcNow;

            using var response = await httpClient.GetAsync(relativeUrl, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Geocoding request failed with HTTP {StatusCode}", (int)response.StatusCode);
                throw new HttpRequestException($"Geocoding HTTP {(int)response.StatusCode}");
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            if (Cache.Count > 2000) Cache.Clear();
            Cache[relativeUrl] = (DateTime.UtcNow, json);
            return json;
        }
        finally
        {
            Gate.Release();
        }
    }

    private static bool TryReadCoordinate(JsonElement element, string property, out double value)
    {
        value = 0;
        return element.TryGetProperty(property, out var raw)
               && double.TryParse(raw.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>
    /// Nominatim lists the house number as its own part ("233, Đường Trần Hưng Đạo, …").
    /// Keep it and join it to the street ("233 Đường Trần Hưng Đạo"); drop only postcodes (5–6 digits) and the country.
    /// </summary>
    private static string? CleanAddress(string? displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName)) return null;
        var parts = displayName.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(part => !PostcodePattern().IsMatch(part))
            .ToList();
        if (parts.Count > 1 && HouseNumberPattern().IsMatch(parts[0]))
        {
            parts[1] = $"{parts[0]} {parts[1]}";
            parts.RemoveAt(0);
        }
        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    [GeneratedRegex(@"^\d{5,6}$")]
    private static partial Regex PostcodePattern();

    [GeneratedRegex(@"^\d{1,5}[A-Za-z]?([/\-]\d{1,4}[A-Za-z]?)*$")]
    private static partial Regex HouseNumberPattern();
}
