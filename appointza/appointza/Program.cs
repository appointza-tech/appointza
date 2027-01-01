using System.IO.Compression;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using appointza;
using appointza.Authentication.Middlewares;
using appointza.integrations.Authentication.Middlewares;
using appointza.Middlewares;
using appointza.Utils;

var contentRoot = AppContext.BaseDirectory;
var wwwrootCandidate = Path.Combine(contentRoot, "wwwroot");
var hasWwwroot = Directory.Exists(wwwrootCandidate);

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = hasWwwroot ? contentRoot : Directory.GetCurrentDirectory(),
    WebRootPath = hasWwwroot ? wwwrootCandidate : "wwwroot",
});

// Server port + frontend API URL: appointza-urls.json next to the exe
var appointzaUrls = AppointzaUrls.Load();
appointzaUrls.BindKestrel(builder);

var serverApiBase = appointzaUrls.ResolveServerApiBaseUrl();
builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
{
    ["ApplicationSettings:baseUrl"] = serverApiBase,
    ["ApplicationSettings:templateBaseUrl"] = $"{serverApiBase}/template"
});
Console.WriteLine($"  apiBaseUrl (server): {serverApiBase}");

// CONFIGURATION
builder.Services.Configure<ApplicationEnvironment>(
    builder.Configuration.GetSection("ApplicationSettings"));

var appSettings = builder.Configuration
    .GetSection("ApplicationSettings")
    .Get<ApplicationEnvironment>()
    ?? throw new InvalidOperationException("ApplicationSettings configuration section is missing.");

AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

// LOGGING
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.AddLog4Net("log4net.config");

// SERVICES
builder.Services.AddControllers()
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.PropertyNamingPolicy = null;
        o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c => c.CustomSchemaIds(type => type.FullName!.Replace("+", ".")));

builder.Services.AddMemoryCache();
builder.Services.AddSingleton<CorsOriginChecker>();
builder.Services.AddCors(options =>
{
    options.AddPolicy("app", policy =>
        policy.SetIsOriginAllowed(origin => CorsOriginChecker.Current?.IsAllowed(origin) == true)
              .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE", "OPTIONS")
              .WithHeaders(
                  "Authorization",
                  "Content-Type",
                  "Idempotency-Key",
                  "If-None-Match",
                  "If-Modified-Since",
                  "X-Organization-Id",
                  "X-Requested-With",
                  "Accept",
                  "x-signalr-user-agent")
              .WithExposedHeaders("ETag")
              .AllowCredentials()
              .SetPreflightMaxAge(TimeSpan.FromHours(1)));
});

var healthChecks = builder.Services.AddHealthChecks()
    .AddNpgSql(appSettings.postgresqlconnection, name: "postgresql", tags: new[] { "ready" });

var redisCs = appSettings.redis?.connection_string;
if (!string.IsNullOrWhiteSpace(redisCs))
{
    healthChecks.AddRedis(redisCs, name: "redis", tags: new[] { "optional" });
}

healthChecks.AddCheck<appointza.Services.WhatsAppCrmHealthCheck>(
    "whatsapp-crm",
    tags: new[] { "optional" });

builder.Services.AddStackExchangeRedisCache(options =>
{
    options.Configuration = appSettings.redis?.connection_string ?? "localhost:6379";
    options.InstanceName = appSettings.redis?.instance_name ?? "appointza";
});

builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
    options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(new[]
    {
        "application/javascript",
        "text/css",
        "image/svg+xml",
    });
});
builder.Services.Configure<BrotliCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // nginx on this host proxies to Kestrel over loopback.
    options.KnownProxies.Add(System.Net.IPAddress.Loopback);
    options.KnownProxies.Add(System.Net.IPAddress.IPv6Loopback);
});
builder.Services.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();
builder.Services.AddSingleton<AppState>();
builder.Services.AddScoped<RequestState>();
builder.Services.AddScoped<IDbProvider, PostgreSQLProvider>();
builder.Services.AddCustomServices();
builder.Services.AddHostedService<appointza.Services.HospitalityNoShowWorker>();
if (appointza.Middlewares.AppointzaRateLimiting.IsEnabled(builder.Environment, builder.Configuration))
{
    builder.Services.AddAppointzaRateLimiter();
}

var app = builder.Build();

CorsOriginChecker.Current = app.Services.GetRequiredService<CorsOriginChecker>();
appointza.Services.HospitalitySchemaBootstrap.ConfigureLogging(
    app.Services.GetRequiredService<ILoggerFactory>());

// Must run before redirects and URL generation so /explore stays on https.
app.UseForwardedHeaders();

app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseMiddleware<ApiRequestTimingMiddleware>();

app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        if (context.Response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true)
            context.Response.ContentType = "text/html; charset=utf-8";

        // BUG-01: browsers must revalidate CORS when Origin changes
        if (!string.IsNullOrEmpty(context.Request.Headers.Origin) &&
            (context.Response.Headers.ContainsKey("Access-Control-Allow-Origin") ||
             context.Request.Method.Equals("OPTIONS", StringComparison.OrdinalIgnoreCase)))
        {
            context.Response.Headers.Append("Vary", "Origin");
        }

        return Task.CompletedTask;
    });
    await next();
});

// SWAGGER is a development tool. Production keeps the API description off the public host.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Prefer the wwwroot next to the published exe (no machine-specific paths).
var staticPathCandidates = new[]
{
    Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "wwwroot")),
    Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "wwwroot")),
    Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "wwwroot")),
};

var appointzaBuildPath = staticPathCandidates.FirstOrDefault(Directory.Exists);
var wwwrootPath = !string.IsNullOrWhiteSpace(appointzaBuildPath)
    ? appointzaBuildPath
    : Path.Combine(AppContext.BaseDirectory, "wwwroot");

if (!Directory.Exists(wwwrootPath))
{
    Directory.CreateDirectory(wwwrootPath);
}

var wwwrootProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(wwwrootPath);

// The UI fetches this before it boots; must run before static files so no wwwroot copy can shadow it.
var browserUrlsPayload = appointzaUrls.ToBrowserPayload();
app.Use(async (ctx, next) =>
{
    if (string.Equals(ctx.Request.Path.Value, AppointzaUrls.RequestPath, StringComparison.OrdinalIgnoreCase))
    {
        ctx.Response.Headers.CacheControl = "no-store";
        await ctx.Response.WriteAsJsonAsync(browserUrlsPayload);
        return;
    }
    await next();
});

// BUG-64: compress before static files so JS/CSS responses can be gzip'd.
app.UseResponseCompression();

// COMMON MIDDLEWARE — routing, CORS, and unknown/inactive subdomain 404s MUST run before
// UseMarketingHtml/UseDefaultFiles/UseStaticFiles so unknown subdomains never fall through to
// wwwroot/index.html (200 homepage) and browser preflights pass on static/API endpoints.
app.UseRouting();
app.UseCors("app");
app.UseSubdomainOrganization();

// Serve prerendered marketing shells before UseDefaultFiles/UseStaticFiles so /plans etc.
// return 200 directly without a trailing-slash 301 redirect.
app.UseMarketingHtml(wwwrootPath, wwwrootProvider);

app.UseDefaultFiles(new DefaultFilesOptions
{
    FileProvider = wwwrootProvider,
    RequestPath = ""
});

static void ApplyStaticCacheHeaders(Microsoft.AspNetCore.StaticFiles.StaticFileResponseContext ctx)
{
    var path = ctx.Context.Request.Path.Value ?? "";
    // Service workers must be revalidated on every load, otherwise browsers can keep a
    // stale firebase-messaging-sw.js for up to a year and push stops working after a deploy.
    var fileName = System.IO.Path.GetFileName(path);
    if (fileName.Equals("firebase-messaging-sw.js", StringComparison.OrdinalIgnoreCase)
        || fileName.Equals("sw.js", StringComparison.OrdinalIgnoreCase))
    {
        ctx.Context.Response.Headers.CacheControl = "no-cache";
        return;
    }
    // Hashed Vite assets under /assets/ — long-lived immutable cache (BUG-64).
    if (path.Contains("/assets/", StringComparison.OrdinalIgnoreCase)
        || System.Text.RegularExpressions.Regex.IsMatch(
            path,
            @"\.(?:js|css|woff2?|ttf|otf|png|jpe?g|gif|webp|svg|ico)$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase))
    {
        // Fingerprinted filenames can be cached aggressively; HTML stays short-lived below.
        if (!path.EndsWith(".html", StringComparison.OrdinalIgnoreCase)
            && !path.EndsWith(".htm", StringComparison.OrdinalIgnoreCase)
            && !path.EndsWith("config.js", StringComparison.OrdinalIgnoreCase)
            && !path.EndsWith("appointza-urls.json", StringComparison.OrdinalIgnoreCase))
        {
            ctx.Context.Response.Headers.CacheControl = "public,max-age=31536000,immutable";
            return;
        }
    }

    if (path.EndsWith(".html", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith("index.html", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith("config.js", StringComparison.OrdinalIgnoreCase))
    {
        ctx.Context.Response.Headers.CacheControl = "no-cache";
    }
}

// Shared wwwroot (config.js, legacy root assets, SPA folders under wwwroot/{segment}/)
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = wwwrootProvider,
    RequestPath = "",
    OnPrepareResponse = ApplyStaticCacheHeaders,
});

// Product UIs: /appointza, /webzys
// DefaultFiles so /webzys/ (trailing slash, no file) serves that SPA's index.html
// instead of falling through to the root Appointza SPA.
foreach (var spaSegment in new[] { "appointza", "webzys" })
{
    var spaPhysicalPath = Path.Combine(wwwrootPath, spaSegment);
    if (!Directory.Exists(spaPhysicalPath))
    {
        continue;
    }

    var spaProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(spaPhysicalPath);
    app.UseDefaultFiles(new DefaultFilesOptions
    {
        FileProvider = spaProvider,
        RequestPath = $"/{spaSegment}"
    });
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = spaProvider,
        RequestPath = $"/{spaSegment}",
        OnPrepareResponse = ApplyStaticCacheHeaders,
    });
    Console.WriteLine($"✅ SPA static files: /{spaSegment} → {spaPhysicalPath}");
}

Console.WriteLine($"✅ wwwroot: {wwwrootPath}");

// ✅ MIDDLEWARE FOR /api/b2b
app.UseMiddleware<ServerToServerAuthMiddleware>();

// ✅ MIDDLEWARE FOR /api/user
app.UseMiddleware<JwtMiddleware>();

// Rate limit after JWT so dashboard partitions can key on the authenticated user id.
if (appointza.Middlewares.AppointzaRateLimiting.IsEnabled(app.Environment, app.Configuration))
{
    app.UseRateLimiter();
}

// ERROR HANDLING — before endpoints so exceptions from controllers are caught
app.UseMiddleware<ErrorHandlerMiddleware>();

// MAP CONTROLLERS
app.MapControllers();

// WhatsApp CRM realtime (org-scoped groups; JWT via middleware or access_token query)
app.MapHub<appointza.Hubs.WhatsAppCrmHub>(appointza.Hubs.WhatsAppCrmHub.HubPath);

static Task WriteSafeHealthJson(HttpContext ctx, HealthReport report)
{
    ctx.Response.ContentType = "application/json";
    return ctx.Response.WriteAsJsonAsync(new { status = report.Status.ToString() });
}

// HEALTH — /health and /health/ready only require "ready" checks (postgresql).
// Optional checks (redis, whatsapp) must not fail readiness.
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false,
});
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = r => r.Tags.Contains("ready"),
    ResponseWriter = WriteSafeHealthJson,
});
app.MapHealthChecks("/health", new HealthCheckOptions
{
    Predicate = r => r.Tags.Contains("ready"),
    ResponseWriter = WriteSafeHealthJson,
});

// BUG-05: unknown /api/* must return JSON 404, never SPA HTML
app.MapFallback("/api/{**slug}", () =>
    Results.Json(new { title = "Not found" }, statusCode: StatusCodes.Status404NotFound));

var rootIndexHtml = Path.Combine(wwwrootPath, "index.html");
var multiPortRootSpa = File.Exists(rootIndexHtml);

if (multiPortRootSpa)
{
    // Multi-port deploy: Appointza UI at wwwroot root (e.g. http://localhost:5000/)
    // Must use the same FileProvider as UseStaticFiles — default WebRoot is not our build output.
    app.MapFallback(async context =>
    {
        if (!PublicSpaPaths.IsAllowed(context.Request.Path.Value))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.Headers.CacheControl = "no-store";
            await context.Response.WriteAsync(PublicSpaPaths.NotFoundHtml);
            return;
        }

        context.Response.ContentType = "text/html; charset=utf-8";
        await context.Response.SendFileAsync(Path.Combine(wwwrootPath, "index.html"));
    });
    Console.WriteLine("✅ Multi-port SPA: Appointza UI at / (wwwroot/index.html)");
}
else
{
    // Combined path deploy: /appointza, /webzys under one host
    app.MapGet("/", () => Results.Redirect("/appointza/"));

    foreach (var spaSegment in new[] { "appointza", "webzys" })
    {
        var indexPhysical = Path.Combine(wwwrootPath, spaSegment, "index.html");
        if (!File.Exists(indexPhysical))
            continue;

        var indexRelative = $"{spaSegment}/index.html";
        var segment = spaSegment;

        app.MapGet($"/{segment}", () => Results.Redirect($"/{segment}/"));
        app.MapGet($"/{segment}/", async (HttpContext ctx) =>
        {
            ctx.Response.ContentType = "text/html; charset=utf-8";
            await ctx.Response.SendFileAsync(indexPhysical);
        });
        app.MapFallbackToFile($"/{segment}/{{**slug}}", indexRelative);
    }

}

app.Run();
