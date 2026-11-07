using Microsoft.Extensions.Configuration;

namespace IGMS.WebApi.Configuration;

public static class CorsSettings
{
    public static string[] GetAllowedOrigins(IConfiguration configuration, bool isDevelopment)
    {
        var origins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        if (origins.Length == 0 && isDevelopment)
            origins = ["http://localhost:5197", "https://localhost:7086", "http://localhost:5002",
                "https://localhost:7002", "https://localhost:50651", "http://localhost:50652",
                "https://localhost:50653", "http://localhost:5173", "http://localhost:5174",
                "http://127.0.0.1:5002"];

        return origins.Select(origin =>
        {
            if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) ||
                (uri.Scheme != "http" && uri.Scheme != "https") || uri.Host.Contains('*') ||
                !string.IsNullOrEmpty(uri.UserInfo) || uri.AbsolutePath != "/" ||
                !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) ||
                (!isDevelopment && uri.Scheme != "https"))
                throw new InvalidOperationException("Cors:AllowedOrigins must contain exact origins without paths; HTTPS is required outside Development.");

            return uri.GetLeftPart(UriPartial.Authority);
        }).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
