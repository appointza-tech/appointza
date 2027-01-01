namespace appointza.Utils;

/// <summary>
/// Known public marketing paths and SPA fallbacks for apex host hard-404 vs org subdomains (BUG-60/62).
/// </summary>
public static class MarketingSpaRouting
{
    static readonly HashSet<string> MarketingExact = new(StringComparer.OrdinalIgnoreCase)
    {
        "/",
        "/plans",
        "/pricing",
        "/features",
        "/use-cases",
        "/explore",
        "/explore-services",
        "/help",
        "/contact",
        "/privacy",
        "/terms",
        "/blog",
        "/demo",
        "/login",
        "/register",
        "/otp",
        "/dashboard",
        "/about",
        "/turf",
        "/delete-account",
        "/deleteaccount",
        "/events",
        "/services",
        "/organisations",
        "/book",
        "/profile",
        "/settings",
    };

    static readonly string[] SpaPrefixes =
    [
        "/organization",
        "/user",
        "/super-admin",
        "/admin",
        "/register/",
        "/template/",
        "/book/",
        "/book-appointment/",
        "/room/",
        "/event/",
        "/turf/",
        "/explore/",
        "/public/",
        "/org/",
        "/explore-",
        "/public-",
        "/appointments",
        "/bookings",
        "/customers",
        "/appointment",
    ];

    static readonly string[] StaticExtensions =
    [
        ".js", ".css", ".map", ".png", ".jpg", ".jpeg", ".gif", ".webp", ".svg",
        ".ico", ".woff", ".woff2", ".ttf", ".json", ".xml", ".txt", ".webmanifest",
        ".wasm",
    ];

    public static bool IsMainMarketingHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
            return true;

        var h = host.Trim().ToLowerInvariant();
        if (h.Contains(':'))
            h = h.Split(':', 2)[0];

        return h is "appointza.com" or "www.appointza.com";
    }

  /// <summary>Org *.appointza.com, *.localhost, or verified custom domains — always SPA, never marketing hard-404.</summary>
    public static bool IsOrganisationPublicHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
            return false;

        var slug = SubdomainHelper.ExtractCustomUrlSlug(host);
        return !string.IsNullOrEmpty(slug);
    }

    public static bool LooksLikeStaticAsset(string path)
    {
        if (string.IsNullOrEmpty(path))
            return false;

        var q = path.IndexOf('?', StringComparison.Ordinal);
        if (q >= 0)
            path = path[..q];

        var dot = path.LastIndexOf('.');
        if (dot < 0)
            return false;

        var ext = path[dot..];
        return StaticExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase);
    }

    public static bool IsKnownSpaPath(string? path)
    {
        if (string.IsNullOrEmpty(path) || path == "/")
            return true;

        path = path.TrimEnd('/');
        if (MarketingExact.Contains(path))
            return true;

        foreach (var prefix in SpaPrefixes)
        {
            if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    public static string NormalizeMarketingPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path == "/")
            return "/";

        var trimmed = path.Split('?', '#')[0].TrimEnd('/');
        return string.IsNullOrEmpty(trimmed) ? "/" : trimmed;
    }

    public static string? PrerenderedIndexRelative(string path, string wwwroot)
    {
        var normalized = NormalizeMarketingPath(path);
        if (normalized == "/")
        {
            var home = Path.Combine(wwwroot, "index.html");
            return File.Exists(home) ? "index.html" : null;
        }

        var relative = $"{normalized.TrimStart('/')}/index.html".Replace('\\', '/');
        var physical = Path.Combine(wwwroot, relative.Replace('/', Path.DirectorySeparatorChar));
        return File.Exists(physical) ? relative : null;
    }
}