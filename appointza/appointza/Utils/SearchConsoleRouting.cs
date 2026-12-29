namespace appointza.Utils;

/// <summary>
/// Search Console cleanup rules (pure, unit-tested): legacy /appointza/* prefix, marketing aliases,
/// images.appointza.com (file host only), and http -> https on Appointza hosts.
/// </summary>
public static class SearchConsoleRouting
{
    public const string ApexOrigin = "https://appointza.com";

    /// <summary>Subdomains that are infrastructure, never business sites.</summary>
    static readonly HashSet<string> InfrastructureSlugs = new(StringComparer.OrdinalIgnoreCase)
    {
        "images", "api", "www", "mail", "smtp", "ftp", "cdn", "static", "admin",
    };

    public static string NormalizeHost(string? host)
    {
        var h = (host ?? "").Trim().ToLowerInvariant();
        if (h.StartsWith("http://", StringComparison.Ordinal) || h.StartsWith("https://", StringComparison.Ordinal))
        {
            try { h = new Uri(h).Host.ToLowerInvariant(); } catch { /* keep raw */ }
        }
        var colon = h.IndexOf(':');
        if (colon >= 0) h = h[..colon];
        return h;
    }

    public static bool IsImagesHost(string? host) => NormalizeHost(host) == "images.appointza.com";

    public static bool IsAppointzaFamilyHost(string? host)
    {
        var h = NormalizeHost(host);
        return h == "appointza.com" || h.EndsWith(".appointza.com", StringComparison.Ordinal);
    }

    public static bool IsInfrastructureSlug(string? slug) =>
        !string.IsNullOrWhiteSpace(slug) && InfrastructureSlugs.Contains(slug.Trim());

    /// <summary>Removes a trailing slash (except for "/").</summary>
    public static string StripTrailingSlash(string path)
    {
        if (string.IsNullOrEmpty(path)) return "/";
        if (path.Length > 1 && path.EndsWith('/'))
        {
            var trimmed = path.TrimEnd('/');
            return trimmed.Length == 0 ? "/" : trimmed;
        }
        return path;
    }

    /// <summary>
    /// Legacy "/appointza" prefix (old combined deploy): /appointza -> /, /appointza/register -> /register.
    /// Returns null when the path is not under the legacy prefix.
    /// </summary>
    public static string? LegacyAppointzaPrefixTarget(string? path)
    {
        var p = path ?? "/";
        if (p.Equals("/appointza", StringComparison.OrdinalIgnoreCase)) return "/";
        if (!p.StartsWith("/appointza/", StringComparison.OrdinalIgnoreCase)) return null;
        var rest = p["/appointza".Length..];
        rest = StripTrailingSlash(rest);
        return string.IsNullOrEmpty(rest) ? "/" : rest;
    }

    /// <summary>Client-side alias routes that should be permanent server redirects.</summary>
    public static string? MarketingAliasTarget(string? path)
    {
        var p = StripTrailingSlash(path ?? "/");
        if (p.Equals("/pricing", StringComparison.OrdinalIgnoreCase)) return "/plans";
        if (p.Equals("/about", StringComparison.OrdinalIgnoreCase)) return "/";
        return null;
    }

    /// <summary>
    /// images.appointza.com only serves files (/api/*, static assets). Page requests go to the apex.
    /// </summary>
    public static bool ImagesHostPathIsFile(string? path)
    {
        var p = path ?? "/";
        if (p.StartsWith("/api/", StringComparison.OrdinalIgnoreCase)) return true;
        if (p.StartsWith("/.well-known/", StringComparison.OrdinalIgnoreCase)) return true;
        if (p.Equals("/robots.txt", StringComparison.OrdinalIgnoreCase) || p.Equals("/sitemap.xml", StringComparison.OrdinalIgnoreCase)) return false;
        return MarketingSpaRouting.LooksLikeStaticAsset(p);
    }

    /// <summary>Target on the apex for a page requested on images.appointza.com (legacy prefix stripped).</summary>
    public static string ImagesHostRedirectTarget(string? path, string? query)
    {
        var p = path ?? "/";
        var legacy = LegacyAppointzaPrefixTarget(p);
        if (legacy != null) p = legacy;
        p = StripTrailingSlash(p);
        var alias = MarketingAliasTarget(p);
        if (alias != null) p = alias;
        return $"{ApexOrigin}{p}{query}";
    }

    /// <summary>
    /// True when the proxy reports the original request was plain http (X-Forwarded-Proto: http).
    /// Only the header is trusted, so a missing header can never cause a redirect loop.
    /// </summary>
    public static bool IsForwardedHttp(string? forwardedProto)
    {
        if (string.IsNullOrWhiteSpace(forwardedProto)) return false;
        var first = forwardedProto.Split(',')[0].Trim();
        return first.Equals("http", StringComparison.OrdinalIgnoreCase);
    }
}
