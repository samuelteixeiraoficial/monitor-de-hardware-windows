using System.Text;

namespace MonitorCore;

public static class HttpSecurity
{
    public const string CspHeader =
        "default-src 'none'; " +
        "script-src 'self'; " +
        "style-src 'self'; " +
        "img-src 'self' data:; " +
        "connect-src 'self'; " +
        "frame-ancestors 'none'; " +
        "base-uri 'none'; " +
        "form-action 'none'";

    private static readonly Dictionary<string, (string ResourceFile, string ContentType, bool IncludeCsp)> StaticRoutes =
        new(StringComparer.Ordinal)
        {
            ["/"] = ("index.html", "text/html; charset=utf-8", true),
            ["/index.html"] = ("index.html", "text/html; charset=utf-8", true),
            ["/favicon.svg"] = ("hardware-monitor.svg", "image/svg+xml", false),
            ["/styles.css"] = ("styles.css", "text/css; charset=utf-8", false),
            ["/theme_init.js"] = ("theme_init.js", "application/javascript; charset=utf-8", false),
            ["/ui_format.js"] = ("ui_format.js", "application/javascript; charset=utf-8", false),
            ["/charts_math.js"] = ("charts_math.js", "application/javascript; charset=utf-8", false),
            ["/charts.js"] = ("charts.js", "application/javascript; charset=utf-8", false),
            ["/ui_rows.js"] = ("ui_rows.js", "application/javascript; charset=utf-8", false),
            ["/app.js"] = ("app.js", "application/javascript; charset=utf-8", false),
        };

    public static bool ValidateHostHeader(string? hostHeader, int port)
    {
        if (string.IsNullOrWhiteSpace(hostHeader) || port is <= 0 or > 65535)
            return false;
        string normalized = hostHeader.Trim().ToLowerInvariant();
        return normalized == $"127.0.0.1:{port}" || normalized == $"localhost:{port}";
    }

    public static bool ValidateOriginHeader(string? originHeader, int port)
    {
        if (originHeader is null)
            return true;
        if (port is <= 0 or > 65535)
            return false;
        string normalized = originHeader.Trim().ToLowerInvariant();
        return normalized == $"http://127.0.0.1:{port}" || normalized == $"http://localhost:{port}";
    }

    public static bool ValidateSecFetchSite(string? secFetchSite)
    {
        if (secFetchSite is null)
            return true;
        string normalized = secFetchSite.Trim().ToLowerInvariant();
        return normalized is "same-origin" or "none";
    }

    public static bool TryResolveStaticRoute(
        string requestPath,
        out string resourceFile,
        out string contentType,
        out bool includeCsp)
    {
        resourceFile = "";
        contentType = "";
        includeCsp = false;

        if (string.IsNullOrEmpty(requestPath)
            || requestPath.Contains('\0')
            || requestPath.Contains('\\')
            || requestPath.Contains("..", StringComparison.Ordinal))
        {
            return false;
        }

        if (StaticRoutes.TryGetValue(requestPath, out (string ResourceFile, string ContentType, bool IncludeCsp) entry))
        {
            resourceFile = entry.ResourceFile;
            contentType = entry.ContentType;
            includeCsp = entry.IncludeCsp;
            return true;
        }

        return false;
    }

    public static byte[] FormatSseEvent(string eventName, string jsonPayload) =>
        Encoding.UTF8.GetBytes($"event: {eventName}\ndata: {jsonPayload}\n\n");
}
