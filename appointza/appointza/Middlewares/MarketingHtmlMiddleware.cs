using System.Security;
using System.Text;
using appointza.Services;
using appointza.Utils;
using Microsoft.Extensions.FileProviders;

namespace appointza.Middlewares;

/// <summary>
/// Serves prerendered marketing index.html shells, www->apex 301, trailing-slash canonicalisation,
/// dynamic /sitemap.xml (marketing + published business sites), and apex-only hard 404s (BUG-60/62).
/// Organisation subdomains and custom domains always fall through to SPA index.
/// </summary>
public class MarketingHtmlMiddleware
{
    readonly RequestDelegate _next;
    readonly string _wwwroot;
    readonly IFileProvider _fileProvider;

    static readonly object SitemapLock = new();
    static string? _cachedSitemapXml;
    static DateTime _sitemapExpiresUtc = DateTime.MinValue;

    static readonly (string Path, string Priority, string ChangeFreq)[] StaticSitemapRoutes =
    [
        ("/", "1.0", "weekly"),
        ("/features", "0.9", "monthly"),
        ("/plans", "0.9", "monthly"),
        ("/use-cases", "0.8", "monthly"),
        ("/demo", "0.8", "monthly"),
        ("/explore", "0.8", "daily"),
        ("/services", "0.6", "daily"),
        ("/events", "0.6", "daily"),
        ("/organisations", "0.6", "daily"),
        ("/help", "0.7", "monthly"),
        ("/contact", "0.7", "monthly"),
        ("/blog", "0.7", "weekly"),
        ("/privacy", "0.4", "yearly"),
        ("/terms", "0.4", "yearly"),
        ("/delete-account", "0.4", "yearly"),
    ];

    public MarketingHtmlMiddleware(RequestDelegate next, string wwwroot, IFileProvider fileProvider)
    {
        _next = next;
        _wwwroot = wwwroot;
        _fileProvider = fileProvider;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!HttpMethods.IsGet(context.Request.Method) &&
            !HttpMethods.IsHead(context.Request.Method))
        {
            await _next(context);
            return;
        }

        var path = context.Request.Path.Value ?? "/";
        var host = context.Request.Host.Host ?? "";

        var query = context.Request.QueryString.HasValue ? context.Request.QueryString.Value : "";

        // SC-1: images.appointza.com is a file host only (/api/Files, static assets).
        // Page URLs there were indexed as soft 404 / duplicates -> 301 to the same path on the apex.
        if (SearchConsoleRouting.IsImagesHost(host) && !SearchConsoleRouting.ImagesHostPathIsFile(path))
        {
            Redirect301(context, SearchConsoleRouting.ImagesHostRedirectTarget(path, query));
            return;
        }

        // SC-2: http:// -> https:// on Appointza hosts (only when the proxy says the request was http).
        if (SearchConsoleRouting.IsAppointzaFamilyHost(host) &&
            !string.Equals(host, "www.appointza.com", StringComparison.OrdinalIgnoreCase) &&
            SearchConsoleRouting.IsForwardedHttp(context.Request.Headers["X-Forwarded-Proto"].ToString()))
        {
            var httpsPath = path;
            if (MarketingSpaRouting.IsMainMarketingHost(host))
            {
                httpsPath = SearchConsoleRouting.LegacyAppointzaPrefixTarget(path) ?? path;
                httpsPath = SearchConsoleRouting.MarketingAliasTarget(httpsPath) ?? httpsPath;
                if (httpsPath.Length > 1 && httpsPath.EndsWith('/'))
                    httpsPath = SearchConsoleRouting.StripTrailingSlash(httpsPath);
            }
            Redirect301(context, $"https://{SearchConsoleRouting.NormalizeHost(host)}{httpsPath}{query}");
            return;
        }

        // SEO-1: 301 redirect www.appointza.com -> https://appointza.com
        if (string.Equals(host, "www.appointza.com", StringComparison.OrdinalIgnoreCase))
        {
            var normalizedTargetPath = SearchConsoleRouting.LegacyAppointzaPrefixTarget(path) ?? path;
            normalizedTargetPath = SearchConsoleRouting.MarketingAliasTarget(normalizedTargetPath) ?? normalizedTargetPath;
            normalizedTargetPath = normalizedTargetPath.Length > 1 && normalizedTargetPath.EndsWith('/')
                ? normalizedTargetPath.TrimEnd('/')
                : normalizedTargetPath;
            var targetUrl = $"https://appointza.com{normalizedTargetPath}{context.Request.QueryString}";
            context.Response.StatusCode = StatusCodes.Status301MovedPermanently;
            context.Response.Headers.Location = targetUrl;
            return;
        }

        // SEO-3: Dynamic sitemap.xml (marketing pages + active published business sites)
        if (string.Equals(path, "/sitemap.xml", StringComparison.OrdinalIgnoreCase))
        {
            var xml = await GetOrBuildSitemapXmlAsync(context.RequestServices);
            context.Response.StatusCode = StatusCodes.Status200OK;
            context.Response.ContentType = "application/xml; charset=utf-8";
            context.Response.Headers.CacheControl = "public, max-age=900";
            if (!HttpMethods.IsHead(context.Request.Method))
            {
                await context.Response.WriteAsync(xml, Encoding.UTF8);
            }
            return;
        }

        if (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("/health", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(path, AppointzaUrls.RequestPath, StringComparison.OrdinalIgnoreCase))
        {
            await _next(context);
            return;
        }

        if (MarketingSpaRouting.LooksLikeStaticAsset(path))
        {
            await _next(context);
            return;
        }

        // SC-3: legacy /appointza/* prefix -> same path without the prefix (301)
        if (MarketingSpaRouting.IsMainMarketingHost(host) &&
            !MarketingSpaRouting.IsOrganisationPublicHost(host))
        {
            var legacyTarget = SearchConsoleRouting.LegacyAppointzaPrefixTarget(path);
            if (legacyTarget != null)
            {
                legacyTarget = SearchConsoleRouting.MarketingAliasTarget(legacyTarget) ?? legacyTarget;
                Redirect301(context, $"{legacyTarget}{query}");
                return;
            }

            // SC-4: client-side aliases -> permanent redirects (/pricing -> /plans, /about -> /)
            var aliasTarget = SearchConsoleRouting.MarketingAliasTarget(path);
            if (aliasTarget != null)
            {
                Redirect301(context, $"{aliasTarget}{query}");
                return;
            }
        }

        // SEO-2: Canonicalise trailing slashes on apex marketing pages with 301 -> no trailing slash
        if (MarketingSpaRouting.IsMainMarketingHost(host) &&
            !MarketingSpaRouting.IsOrganisationPublicHost(host) &&
            path.Length > 1 &&
            path.EndsWith('/') &&
            MarketingSpaRouting.IsKnownSpaPath(path))
        {
            var canonicalPath = path.TrimEnd('/');
            context.Response.StatusCode = StatusCodes.Status301MovedPermanently;
            context.Response.Headers.Location = $"{canonicalPath}{context.Request.QueryString}";
            return;
        }

        // Trailing slash → serve prerendered folder index when present
        var prerenderRelative = MarketingSpaRouting.PrerenderedIndexRelative(path, _wwwroot);
        if (prerenderRelative != null)
        {
            var file = _fileProvider.GetFileInfo(prerenderRelative);
            if (file.Exists)
            {
                context.Response.ContentType = "text/html; charset=utf-8";
                context.Response.Headers.CacheControl = "public, max-age=300";
                if (HttpMethods.IsHead(context.Request.Method))
                {
                    context.Response.StatusCode = StatusCodes.Status200OK;
                    return;
                }

                await context.Response.SendFileAsync(file.PhysicalPath!);
                return;
            }
        }

        // Apex marketing host: unknown public URLs → 404.html with 404 status
        if (MarketingSpaRouting.IsMainMarketingHost(host) &&
            !MarketingSpaRouting.IsOrganisationPublicHost(host) &&
            !MarketingSpaRouting.IsKnownSpaPath(path))
        {
            var notFound = Path.Combine(_wwwroot, "404.html");
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.Headers.CacheControl = "no-store";

            if (File.Exists(notFound) && !HttpMethods.IsHead(context.Request.Method))
                await context.Response.SendFileAsync(notFound);
            return;
        }

        await _next(context);
    }

    static void Redirect301(HttpContext context, string location)
    {
        context.Response.StatusCode = StatusCodes.Status301MovedPermanently;
        context.Response.Headers.Location = location;
    }

    public static string BuildSitemapXml(IEnumerable<(string Slug, string OrgLocTempId, DateTime? UpdatedUtc)> businessSites, DateTime todayUtc)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        sb.AppendLine("<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">");
        var todayStr = todayUtc.ToString("yyyy-MM-dd");

        foreach (var route in StaticSitemapRoutes)
        {
            var loc = route.Path == "/" ? "https://appointza.com/" : $"https://appointza.com{route.Path}";
            sb.AppendLine("  <url>");
            sb.AppendLine($"    <loc>{SecurityElement.Escape(loc)}</loc>");
            sb.AppendLine($"    <lastmod>{todayStr}</lastmod>");
            sb.AppendLine($"    <changefreq>{route.ChangeFreq}</changefreq>");
            sb.AppendLine($"    <priority>{route.Priority}</priority>");
            sb.AppendLine("  </url>");
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var site in businessSites)
        {
            var lastmod = (site.UpdatedUtc ?? todayUtc).ToString("yyyy-MM-dd");
            if (!string.IsNullOrWhiteSpace(site.OrgLocTempId))
            {
                var templateUrl = $"https://appointza.com/template/{Uri.EscapeDataString(site.OrgLocTempId.Trim())}";
                if (seen.Add(templateUrl))
                {
                    sb.AppendLine("  <url>");
                    sb.AppendLine($"    <loc>{SecurityElement.Escape(templateUrl)}</loc>");
                    sb.AppendLine($"    <lastmod>{lastmod}</lastmod>");
                    sb.AppendLine("    <changefreq>weekly</changefreq>");
                    sb.AppendLine("    <priority>0.6</priority>");
                    sb.AppendLine("  </url>");
                }
            }
            if (!string.IsNullOrWhiteSpace(site.Slug) && !site.Slug.Contains('.') && !site.Slug.Contains('/'))
            {
                var subUrl = $"https://{site.Slug.Trim().ToLowerInvariant()}.appointza.com/";
                if (seen.Add(subUrl))
                {
                    sb.AppendLine("  <url>");
                    sb.AppendLine($"    <loc>{SecurityElement.Escape(subUrl)}</loc>");
                    sb.AppendLine($"    <lastmod>{lastmod}</lastmod>");
                    sb.AppendLine("    <changefreq>weekly</changefreq>");
                    sb.AppendLine("    <priority>0.6</priority>");
                    sb.AppendLine("  </url>");
                }
            }
        }

        sb.AppendLine("</urlset>");
        return sb.ToString();
    }

    static async Task<string> GetOrBuildSitemapXmlAsync(IServiceProvider services)
    {
        var now = DateTime.UtcNow;
        lock (SitemapLock)
        {
            if (_cachedSitemapXml != null && now < _sitemapExpiresUtc)
                return _cachedSitemapXml;
        }

        var sites = new List<(string Slug, string OrgLocTempId, DateTime? UpdatedUtc)>();
        try
        {
            var dbProvider = services.GetService<IDbProvider>();
            if (dbProvider != null)
            {
                using IDb db = await dbProvider.GetDb();
                await db.Connect();
                using var cmd = db.GetCommand(@"
                    SELECT
                        COALESCE(ol.customurl, '') AS customurl,
                        COALESCE(ol.orgloctempid, '') AS orgloctempid,
                        GREATEST(COALESCE(ol.modifiedon, ol.createdon), COALESCE(o.modifiedon, o.createdon)) AS updated_at
                    FROM organisationlocation ol
                    INNER JOIN organisation o ON o.id = ol.organisationid
                    WHERE COALESCE(ol.isactive, TRUE) = TRUE
                      AND COALESCE(o.isactive, TRUE) = TRUE
                      AND COALESCE(ol.issuspended, FALSE) = FALSE
                      AND COALESCE(o.issuspended, FALSE) = FALSE
                      AND (COALESCE(ol.orgloctempid, '') <> '' OR COALESCE(ol.customurl, '') <> '')
                    ORDER BY ol.id DESC
                    LIMIT 2000;");
                using var reader = await db.Execute(cmd);
                while (await reader.ReadAsync())
                {
                    var slug = reader["customurl"] == DBNull.Value ? "" : reader["customurl"].ToString() ?? "";
                    var tempId = reader["orgloctempid"] == DBNull.Value ? "" : reader["orgloctempid"].ToString() ?? "";
                    DateTime? updated = reader["updated_at"] == DBNull.Value ? null : Convert.ToDateTime(reader["updated_at"]);
                    sites.Add((slug, tempId, updated));
                }
            }
        }
        catch
        {
            // Fallback gracefully to static marketing routes if DB is unreachable
        }

        var xml = BuildSitemapXml(sites, now);
        lock (SitemapLock)
        {
            _cachedSitemapXml = xml;
            _sitemapExpiresUtc = now.AddMinutes(15);
        }
        return xml;
    }
}

public static class MarketingHtmlMiddlewareExtensions
{
    public static IApplicationBuilder UseMarketingHtml(
        this IApplicationBuilder app,
        string wwwroot,
        IFileProvider fileProvider)
    {
        return app.UseMiddleware<MarketingHtmlMiddleware>(wwwroot, fileProvider);
    }
}