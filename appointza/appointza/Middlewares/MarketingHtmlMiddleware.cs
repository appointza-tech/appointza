using appointza.Utils;
using Microsoft.Extensions.FileProviders;

namespace appointza.Middlewares;

/// <summary>
/// Serves prerendered marketing index.html shells and apex-only hard 404s (BUG-60/62).
/// Organisation subdomains and custom domains always fall through to SPA index.
/// </summary>
public class MarketingHtmlMiddleware
{
    readonly RequestDelegate _next;
    readonly string _wwwroot;
    readonly IFileProvider _fileProvider;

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

        var host = context.Request.Host.Host;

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