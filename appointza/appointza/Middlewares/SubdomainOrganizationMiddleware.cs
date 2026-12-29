using appointza.Services;
using appointza.Utils;
using Microsoft.AspNetCore.Hosting;

namespace appointza.Middlewares
{
    /// <summary>
    /// Resolves organisation from custom URL subdomain and redirects to /template/{orgloctempid}.
    /// Example: awonderonesurprise.localhost:5000 → /template/{guid}
    /// </summary>
    public class SubdomainOrganizationMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<SubdomainOrganizationMiddleware> _logger;

        public SubdomainOrganizationMiddleware(RequestDelegate next, ILogger<SubdomainOrganizationMiddleware> logger)
        {
            _next = next;
            _logger = logger;
        }

        static bool NeedsOrganisationResolve(string path)
        {
            if (string.IsNullOrEmpty(path) || path == "/") return true;
            if (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>Page navigation (not /api, not a static asset) that search engines could index.</summary>
        static bool IsHtmlNavigation(HttpRequest request, string path)
        {
            if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method)) return false;
            if (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase)) return false;
            if (path.StartsWith("/health", StringComparison.OrdinalIgnoreCase)) return false;
            if (MarketingSpaRouting.LooksLikeStaticAsset(path)) return false;
            return true;
        }

        static async Task WriteBusinessSiteNotFoundAsync(HttpContext context)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers["X-Robots-Tag"] = "noindex";
            if (HttpMethods.IsHead(context.Request.Method)) return;
            await context.Response.WriteAsync(
                "<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\" />" +
                "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\" />" +
                "<meta name=\"robots\" content=\"noindex\" /><title>Business site not found | Appointza</title>" +
                "<style>body{margin:0;min-height:100vh;display:flex;align-items:center;justify-content:center;" +
                "font-family:Inter,system-ui,sans-serif;background:#f5f7f9;color:#1a1a1a}main{text-align:center;padding:2rem}" +
                "h1{font-size:1.5rem;margin:0 0 .5rem}p{color:#5b6572;margin:0 0 1.25rem}a{color:#2a5af5;text-decoration:none;font-weight:500}</style>" +
                "</head><body><main><h1>Business site not found</h1>" +
                "<p>This business website does not exist or is no longer active.</p>" +
                "<p><a href=\"https://appointza.com/\">Go to Appointza</a> &middot; <a href=\"https://appointza.com/explore\">Explore businesses</a></p>" +
                "</main></body></html>");
        }

        public async Task InvokeAsync(
            HttpContext context,
            OrganisationService organisationService,
            OrganisationLocationService organisationLocationService)
        {
            try
            {
                var host = context.Request.Host.Host;
                var customUrlSlug = SubdomainHelper.ExtractCustomUrlSlug(host);
                if (string.IsNullOrEmpty(customUrlSlug) && SubdomainHelper.IsCustomDomainHost(host))
                {
                    customUrlSlug = host.Trim().ToLowerInvariant();
                }
                var path = context.Request.Path.Value ?? "";

                context.Items["CustomUrlSlug"] = customUrlSlug ?? "";

                if (!string.IsNullOrEmpty(customUrlSlug))
                {
                    var isHtmlNavigation = IsHtmlNavigation(context.Request, path);

                    // Skip DB work for SPA assets (/template/*, JS/CSS). Resolve for /, /api/* and page navigations
                    // so unknown/inactive business subdomains can return a real 404 instead of the SPA shell (200).
                    if (NeedsOrganisationResolve(path) || isHtmlNavigation)
                    {
                        _logger.LogInformation("Processing request for custom URL subdomain: {CustomUrl}", customUrlSlug);

                        // Single SQL-filtered lookup (no full-table scan).
                        var publicSite = await organisationLocationService.ResolvePublicSiteByCustomUrl(customUrlSlug);

                        if (publicSite != null && publicSite.id > 0)
                        {
                            context.Items["OrganizationId"] = publicSite.organisationid;
                            context.Items["OrganisationLocationId"] = publicSite.id;

                            var organization = await organisationService.GetOrganisationByCustomUrl(customUrlSlug);
                            if (organization != null)
                            {
                                context.Items["CurrentOrganization"] = organization;
                                context.Items["OrganizationName"] = organization.organisationname;
                                _logger.LogInformation(
                                    "Found organization: {OrganizationName} (ID: {OrganizationId}) for custom URL: {CustomUrl}",
                                    organization.organisationname,
                                    organization.organisationid,
                                    customUrlSlug);
                            }
                        }
                        else
                        {
                            _logger.LogWarning("No organization found for custom URL: {CustomUrl}", customUrlSlug);
                            context.Items["OrganizationId"] = 0;

                            // SC-5: unknown or inactive business subdomain -> real HTTP 404 (not the homepage shell).
                            if (isHtmlNavigation)
                            {
                                await WriteBusinessSiteNotFoundAsync(context);
                                return;
                            }
                        }

                        // Server-side redirect: subdomain root → same renderer as /template/{orgloctempid}
                        if (HttpMethods.IsGet(context.Request.Method)
                            && (path == "/" || string.IsNullOrEmpty(path)))
                        {
                            var orgLocTempId = publicSite?.orgloctempid?.Trim() ?? "";

                            if (string.IsNullOrEmpty(orgLocTempId) && publicSite?.id > 0)
                            {
                                orgLocTempId = (await organisationLocationService.GetOrgLocTempIdByLocationId(
                                    publicSite.id)).Trim();
                            }

                            if (!string.IsNullOrEmpty(orgLocTempId))
                            {
                                var target = $"/template/{Uri.EscapeDataString(orgLocTempId)}";
                                _logger.LogInformation(
                                    "Redirecting subdomain {CustomUrl} to {Target}",
                                    customUrlSlug,
                                    target);
                                context.Response.Redirect(target, permanent: false);
                                return;
                            }

                            _logger.LogWarning(
                                "Subdomain {CustomUrl} matched but orgloctempid is missing on location {LocationId}",
                                customUrlSlug,
                                publicSite?.id ?? 0);
                        }
                    }
                    else
                    {
                        context.Items["OrganizationId"] = 0;
                    }
                }
                else
                {
                    _logger.LogInformation("No custom URL subdomain detected");
                    context.Items["OrganizationId"] = 0;

                    if (path == "/" || string.IsNullOrEmpty(path))
                    {
                        try
                        {
                            var webHostEnvironment = context.RequestServices.GetRequiredService<IWebHostEnvironment>();
                            var indexPath = Path.Combine(webHostEnvironment.WebRootPath, "index.html");

                            if (File.Exists(indexPath))
                            {
                                _logger.LogInformation("Serving index.html from: {IndexPath}", indexPath);
                                context.Response.ContentType = "text/html";
                                await context.Response.SendFileAsync(indexPath);
                                return;
                            }

                            _logger.LogWarning("Index.html not found at: {IndexPath}", indexPath);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, "Error serving index.html");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in SubdomainOrganizationMiddleware");
            }

            await _next(context);
        }
    }

    public static class SubdomainOrganizationMiddlewareExtensions
    {
        public static IApplicationBuilder UseSubdomainOrganization(this IApplicationBuilder builder)
        {
            return builder.UseMiddleware<SubdomainOrganizationMiddleware>();
        }
    }
}
