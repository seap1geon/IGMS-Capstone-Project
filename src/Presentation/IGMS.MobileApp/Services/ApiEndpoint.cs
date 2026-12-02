namespace IGMS.MobileApp.Services;

/// <summary>
/// Địa chỉ IGMS.WebApi mà ứng dụng gọi tới. Web và mobile dùng chung một WebApi:
/// - Bản Debug (chạy local): máy ảo Android gọi http://10.0.2.2:5033/, Windows/iOS gọi http://localhost:5033/.
/// - Bản Release (deploy): https://igms-webapi.onrender.com/.
/// Người dùng có thể đổi địa chỉ trong "Thêm → Máy chủ API"; địa chỉ lưu trong Preferences
/// và được dùng từ lần mở ứng dụng tiếp theo.
/// </summary>
public static class ApiEndpoint
{
    public const string CloudUrl = "https://igms-webapi.onrender.com/";
    public const string LocalAndroidEmulatorUrl = "http://10.0.2.2:5033/";
    public const string LocalHostUrl = "http://localhost:5033/";

    private const string PreferenceKey = "igms_api_base_url";

    public static string LocalUrl =>
        DeviceInfo.Current.Platform == DevicePlatform.Android ? LocalAndroidEmulatorUrl : LocalHostUrl;

    public static string DefaultUrl
    {
        get
        {
#if DEBUG
            return LocalUrl;
#else
            return CloudUrl;
#endif
        }
    }

    /// <summary>Địa chỉ người dùng đã lưu, hoặc null nếu dùng mặc định theo bản build.</summary>
    public static string? SavedUrl
    {
        get
        {
            var value = Preferences.Default.Get(PreferenceKey, string.Empty);
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }
    }

    public static Uri Resolve()
    {
        var saved = SavedUrl;
        return saved != null && TryNormalize(saved, out var uri) ? uri : new Uri(DefaultUrl);
    }

    /// <summary>Lưu địa chỉ mới; chuỗi rỗng là quay về mặc định. Trả về false nếu địa chỉ không hợp lệ.</summary>
    public static bool Save(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            Preferences.Default.Remove(PreferenceKey);
            return true;
        }

        if (!TryNormalize(url, out var uri)) return false;
        Preferences.Default.Set(PreferenceKey, uri.ToString());
        return true;
    }

    public static bool TryNormalize(string url, out Uri uri)
    {
        var text = url.Trim();
        if (!text.EndsWith('/')) text += "/";
        if (Uri.TryCreate(text, UriKind.Absolute, out var parsed)
            && (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps))
        {
            uri = parsed;
            return true;
        }

        uri = new Uri(DefaultUrl);
        return false;
    }
}
