namespace appointza.Middlewares
{
    /// <summary>
    /// Adds baseline browser security headers. CSP is Report-Only until console reports are clean.
    /// </summary>
    public sealed class SecurityHeadersMiddleware
    {
        // From appointza-bug-list-v2 BUG-04 (Report-Only; allow Razorpay, GTM, Maps, fonts, Google sign-in).
        private const string CspReportOnly =
            "default-src 'self'; base-uri 'self'; object-src 'none'; " +
            "frame-ancestors 'self' https://*.appointza.com; " +
            "script-src 'self' https://www.googletagmanager.com https://checkout.razorpay.com " +
            "https://maps.googleapis.com https://www.gstatic.com https://accounts.google.com 'unsafe-inline' https://www.clarity.ms https://*.clarity.ms; " +
            "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
            "font-src 'self' https://fonts.gstatic.com; " +
            "img-src 'self' data: blob: https: https://www.clarity.ms https://*.clarity.ms; " +
            "connect-src 'self' https://*.appointza.com https://*.googleapis.com https://api.razorpay.com " +
            "https://www.google-analytics.com https://www.clarity.ms https://*.clarity.ms; " +
            "frame-src https://api.razorpay.com https://accounts.google.com";

        private readonly RequestDelegate _next;

        public SecurityHeadersMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task Invoke(HttpContext context)
        {
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;

                if (IsHttpsRequest(context) && !headers.ContainsKey("Strict-Transport-Security"))
                {
                    headers["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
                }

                headers["X-Content-Type-Options"] = "nosniff";
                headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
                headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(self), payment=(self)";
                headers["X-Frame-Options"] = "SAMEORIGIN";
                headers["Content-Security-Policy-Report-Only"] = CspReportOnly;

                return Task.CompletedTask;
            });

            await _next(context);
        }

        private static bool IsHttpsRequest(HttpContext context)
        {
            if (context.Request.IsHttps)
                return true;

            var forwarded = context.Request.Headers["X-Forwarded-Proto"].ToString();
            return string.Equals(forwarded, "https", StringComparison.OrdinalIgnoreCase);
        }
    }
}
