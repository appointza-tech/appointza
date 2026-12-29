using System.Reflection;
using System.Text;
using appointza.Middlewares;
using appointza.Utils;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Xunit;

namespace appointza.Tests;

/// <summary>Search Console cleanup: redirects, real 404s and sitemap entries.</summary>
public class SearchConsoleRoutingTests
{
    [Theory]
    [InlineData("/appointza", "/")]
    [InlineData("/appointza/", "/")]
    [InlineData("/appointza/register", "/register")]
    [InlineData("/appointza/plans/", "/plans")]
    [InlineData("/Appointza/features", "/features")]
    [InlineData("/appointzax", null)]
    [InlineData("/plans", null)]
    [InlineData("/", null)]
    public void LegacyAppointzaPrefix_IsStripped(string path, string? expected)
    {
        Assert.Equal(expected, SearchConsoleRouting.LegacyAppointzaPrefixTarget(path));
    }

    [Theory]
    [InlineData("/pricing", "/plans")]
    [InlineData("/pricing/", "/plans")]
    [InlineData("/about", "/")]
    [InlineData("/plans", null)]
    [InlineData("/services", null)]
    public void MarketingAliases_MapToCanonicalPages(string path, string? expected)
    {
        Assert.Equal(expected, SearchConsoleRouting.MarketingAliasTarget(path));
    }

    [Theory]
    [InlineData("/api/Files/Get?id=1", true)]
    [InlineData("/api/Files/Get", true)]
    [InlineData("/.well-known/acme-challenge/abc", true)]
    [InlineData("/images/appointza-logo.png", true)]
    [InlineData("/assets/index-abc.js", true)]
    [InlineData("/", false)]
    [InlineData("/plans", false)]
    [InlineData("/robots.txt", false)]
    [InlineData("/sitemap.xml", false)]
    public void ImagesHost_ServesOnlyFiles(string path, bool isFile)
    {
        Assert.Equal(isFile, SearchConsoleRouting.ImagesHostPathIsFile(path));
    }

    [Theory]
    [InlineData("/", "", "https://appointza.com/")]
    [InlineData("/plans", "", "https://appointza.com/plans")]
    [InlineData("/plans/", "?a=1", "https://appointza.com/plans?a=1")]
    [InlineData("/appointza/register", "", "https://appointza.com/register")]
    [InlineData("/pricing", "", "https://appointza.com/plans")]
    public void ImagesHost_PageRedirectsGoToApex(string path, string query, string expected)
    {
        Assert.Equal(expected, SearchConsoleRouting.ImagesHostRedirectTarget(path, query));
    }

    [Theory]
    [InlineData("http", true)]
    [InlineData("HTTP", true)]
    [InlineData("http, https", true)]
    [InlineData("https", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ForwardedHttp_OnlyWhenProxySaysHttp(string? header, bool expected)
    {
        Assert.Equal(expected, SearchConsoleRouting.IsForwardedHttp(header));
    }

    [Fact]
    public void ImagesHost_IsRecognised()
    {
        Assert.True(SearchConsoleRouting.IsImagesHost("images.appointza.com"));
        Assert.True(SearchConsoleRouting.IsImagesHost("IMAGES.appointza.com:443"));
        Assert.False(SearchConsoleRouting.IsImagesHost("appointza.com"));
        Assert.True(SearchConsoleRouting.IsInfrastructureSlug("images"));
    }

    static async Task<(int Status, string? Location, string Body, HttpContext Ctx, bool NextCalled)> RunMarketingAsync(
        string host, string path, string? query = null, string? forwardedProto = null, string method = "GET")
    {
        var root = Path.Combine(Path.GetTempPath(), "appointza-sc-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, "404.html"), "<html><body>Not found</body></html>");
        try
        {
            var nextCalled = false;
            var mw = new MarketingHtmlMiddleware(_ => { nextCalled = true; return Task.CompletedTask; }, root, new PhysicalFileProvider(root));
            var ctx = new DefaultHttpContext();
            ctx.Request.Method = method;
            ctx.Request.Scheme = "https";
            ctx.Request.Host = new HostString(host);
            ctx.Request.Path = path;
            if (query != null) ctx.Request.QueryString = new QueryString(query);
            if (forwardedProto != null) ctx.Request.Headers["X-Forwarded-Proto"] = forwardedProto;
            ctx.Response.Body = new MemoryStream();
            await mw.InvokeAsync(ctx);
            ctx.Response.Body.Position = 0;
            var body = await new StreamReader(ctx.Response.Body, Encoding.UTF8).ReadToEndAsync();
            return (ctx.Response.StatusCode, ctx.Response.Headers.Location.ToString() is { Length: > 0 } l ? l : null, body, ctx, nextCalled);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { /* temp cleanup */ }
        }
    }

    [Theory]
    [InlineData("/appointza", "/")]
    [InlineData("/appointza/register", "/register")]
    [InlineData("/appointza/plans/", "/plans")]
    [InlineData("/pricing", "/plans")]
    [InlineData("/about", "/")]
    public async Task Apex_LegacyPrefixAndAliases_Redirect301(string path, string expected)
    {
        var r = await RunMarketingAsync("appointza.com", path);
        Assert.Equal(StatusCodes.Status301MovedPermanently, r.Status);
        Assert.Equal(expected, r.Location);
        Assert.False(r.NextCalled);
    }

    [Fact]
    public async Task Apex_LegacyPrefix_KeepsQueryString()
    {
        var r = await RunMarketingAsync("appointza.com", "/appointza/explore", "?search=salon");
        Assert.Equal(StatusCodes.Status301MovedPermanently, r.Status);
        Assert.Equal("/explore?search=salon", r.Location);
    }

    [Fact]
    public async Task Www_RedirectsToApex_AndStripsLegacyPrefix()
    {
        var r = await RunMarketingAsync("www.appointza.com", "/appointza/features");
        Assert.Equal(StatusCodes.Status301MovedPermanently, r.Status);
        Assert.Equal("https://appointza.com/features", r.Location);
    }

    [Theory]
    [InlineData("/", "https://appointza.com/")]
    [InlineData("/plans", "https://appointza.com/plans")]
    [InlineData("/appointza/register", "https://appointza.com/register")]
    public async Task ImagesHost_Pages_Redirect301ToApex(string path, string expected)
    {
        var r = await RunMarketingAsync("images.appointza.com", path);
        Assert.Equal(StatusCodes.Status301MovedPermanently, r.Status);
        Assert.Equal(expected, r.Location);
    }

    [Theory]
    [InlineData("/api/Files/Get")]
    [InlineData("/images/appointza-logo.png")]
    public async Task ImagesHost_Files_AreStillServed(string path)
    {
        var r = await RunMarketingAsync("images.appointza.com", path);
        Assert.True(r.NextCalled);
        Assert.NotEqual(StatusCodes.Status301MovedPermanently, r.Status);
    }

    [Fact]
    public async Task Http_ForwardedProto_RedirectsToHttps()
    {
        var r = await RunMarketingAsync("appointza.com", "/plans", forwardedProto: "http");
        Assert.Equal(StatusCodes.Status301MovedPermanently, r.Status);
        Assert.Equal("https://appointza.com/plans", r.Location);
    }

    [Fact]
    public async Task Https_WithoutForwardedHttp_DoesNotRedirectToHttps()
    {
        var r = await RunMarketingAsync("appointza.com", "/this-page-does-not-exist");
        Assert.NotEqual(StatusCodes.Status301MovedPermanently, r.Status);
    }

    [Theory]
    [InlineData("/this-page-does-not-exist")]
    [InlineData("/some/garbage/url")]
    public async Task Apex_UnknownUrls_ReturnReal404(string path)
    {
        var r = await RunMarketingAsync("appointza.com", path);
        Assert.Equal(StatusCodes.Status404NotFound, r.Status);
        Assert.False(r.NextCalled);
    }

    [Theory]
    [InlineData("/services")]
    [InlineData("/events")]
    [InlineData("/organisations")]
    public async Task Apex_BrowsePages_AreNot404(string path)
    {
        var r = await RunMarketingAsync("appointza.com", path);
        Assert.NotEqual(StatusCodes.Status404NotFound, r.Status);
        Assert.True(r.NextCalled);
    }

    [Fact]
    public async Task BusinessSubdomain_UnknownPage_IsNotApex404()
    {
        // Org subdomains are handled by SubdomainOrganizationMiddleware, not the apex hard-404.
        var r = await RunMarketingAsync("somebusiness.appointza.com", "/this-page-does-not-exist");
        Assert.NotEqual(StatusCodes.Status404NotFound, r.Status);
    }

    [Fact]
    public void Sitemap_IncludesBrowsePagesAndBusinessSites()
    {
        var sites = new[]
        {
            ("napz", "2bfeae5a-0000-0000-0000-000000000002", (DateTime?)null),
        };
        var xml = MarketingHtmlMiddleware.BuildSitemapXml(sites, new DateTime(2026, 12, 29, 0, 0, 0, DateTimeKind.Utc));
        Assert.Contains("<loc>https://appointza.com/services</loc>", xml);
        Assert.Contains("<loc>https://appointza.com/events</loc>", xml);
        Assert.Contains("<loc>https://appointza.com/organisations</loc>", xml);
        Assert.Contains("<loc>https://napz.appointza.com/</loc>", xml);
        Assert.DoesNotContain("www.appointza.com", xml);
        Assert.DoesNotContain("images.appointza.com", xml);
        Assert.DoesNotContain("/appointza/", xml);
    }

    [Fact]
    public async Task UnknownBusinessSubdomain_Returns404PageWithNoindex()
    {
        var method = typeof(SubdomainOrganizationMiddleware).GetMethod(
            "WriteBusinessSiteNotFoundAsync", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);
        var ctx = new DefaultHttpContext();
        ctx.Request.Method = "GET";
        ctx.Response.Body = new MemoryStream();
        await (Task)method!.Invoke(null, new object[] { ctx })!;
        ctx.Response.Body.Position = 0;
        var body = await new StreamReader(ctx.Response.Body).ReadToEndAsync();
        Assert.Equal(StatusCodes.Status404NotFound, ctx.Response.StatusCode);
        Assert.Equal("noindex", ctx.Response.Headers["X-Robots-Tag"].ToString());
        Assert.Contains("noindex", body);
        Assert.Contains("Business site not found", body);
    }

    [Theory]
    [InlineData("GET", "/", true)]
    [InlineData("HEAD", "/about-us", true)]
    [InlineData("GET", "/api/Organisation/Get", false)]
    [InlineData("GET", "/assets/index.js", false)]
    [InlineData("POST", "/", false)]
    public void BusinessSubdomain_OnlyPageNavigationsGet404(string method, string path, bool expected)
    {
        var m = typeof(SubdomainOrganizationMiddleware).GetMethod(
            "IsHtmlNavigation", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(m);
        var ctx = new DefaultHttpContext();
        ctx.Request.Method = method;
        Assert.Equal(expected, (bool)m!.Invoke(null, new object[] { ctx.Request, path })!);
    }
}
