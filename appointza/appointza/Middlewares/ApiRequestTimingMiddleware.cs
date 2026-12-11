using System.Diagnostics;
using System.Globalization;

namespace appointza.Middlewares
{
    /// <summary>
    /// BUG-68: lightweight timing for /api requests — Server-Timing header + warn when slow.
    /// Does not log bodies or secrets.
    /// </summary>
    public sealed class ApiRequestTimingMiddleware
    {
        public const int WarnThresholdMs = 1000;

        private readonly RequestDelegate _next;
        private readonly ILogger<ApiRequestTimingMiddleware> _logger;

        public ApiRequestTimingMiddleware(RequestDelegate next, ILogger<ApiRequestTimingMiddleware> logger)
        {
            _next = next;
            _logger = logger;
        }

        public async Task Invoke(HttpContext context)
        {
            var path = context.Request.Path.Value ?? string.Empty;
            if (!path.StartsWith("/api", StringComparison.OrdinalIgnoreCase))
            {
                await _next(context);
                return;
            }

            var sw = Stopwatch.StartNew();
            var timingAttached = false;

            void AttachServerTiming()
            {
                if (timingAttached || context.Response.Headers.ContainsKey("Server-Timing"))
                {
                    timingAttached = true;
                    return;
                }

                var dur = sw.Elapsed.TotalMilliseconds;
                context.Response.Headers["Server-Timing"] =
                    "app;dur=" + dur.ToString("0.0", CultureInfo.InvariantCulture);
                timingAttached = true;
            }

            context.Response.OnStarting(() =>
            {
                AttachServerTiming();
                return Task.CompletedTask;
            });

            try
            {
                await _next(context);
            }
            finally
            {
                sw.Stop();
                if (!context.Response.HasStarted)
                    AttachServerTiming();

                var elapsedMs = sw.Elapsed.TotalMilliseconds;
                if (elapsedMs >= WarnThresholdMs)
                {
                    _logger.LogWarning(
                        "Slow API {Method} {Path} status={StatusCode} elapsed_ms={ElapsedMs:0}",
                        context.Request.Method,
                        path,
                        context.Response.StatusCode,
                        elapsedMs);
                }
            }
        }
    }
}
