namespace appointza.Utils
{
    /// <summary>
    /// Browser routes that should receive the SPA shell. Anything else is a 404,
    /// including unknown marketing URLs such as a removed page.
    /// </summary>
    public static class PublicSpaPaths
    {
        static readonly string[] Exact =
        {
            "/",
            "/login",
            "/register",
            "/otp",
            "/plans",
            "/demo",
            "/use-cases",
            "/features",
            "/contact",
            "/help",
            "/blog",
            "/terms",
            "/privacy",
            "/turf",
            "/explore",
            "/explore-services",
            "/events",
            "/services",
            "/organisations",
            "/dashboard",
            "/book",
            "/profile",
            "/settings",
            "/admin",
            "/admin/login",
            "/delete-account",
            "/deleteaccount",
            "/pricing",
            "/about",
        };

        static readonly string[] Prefixes =
        {
            "/organization",
            "/user",
            "/super-admin",
            "/register/",
            "/book-appointment/",
            "/template/",
            "/explore/",
            "/public/",
            "/org/",
            "/campusza",
            "/appointza",
            "/webzys",
        };

        public const string NotFoundHtml =
            "<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\" />" +
            "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\" />" +
            "<meta name=\"robots\" content=\"noindex\" /><title>Page not found | Appointza</title>" +
            "<style>body{margin:0;min-height:100vh;display:flex;align-items:center;justify-content:center;" +
            "font-family:Inter,system-ui,sans-serif;background:#f5f7f9;color:#1a1a1a}main{text-align:center;padding:2rem}" +
            "h1{font-size:1.5rem;margin:0 0 .5rem}p{color:#5b6572;margin:0 0 1.25rem}a{color:#2a5af5;text-decoration:none;font-weight:500}</style>" +
            "</head><body><main><h1>Page not found</h1><p>This URL is not a public Appointza page.</p>" +
            "<p><a href=\"/\">Back to home</a></p></main></body></html>";

        public static bool IsAllowed(string? path)
        {
            var value = (path ?? "").Trim();
            if (value.Length == 0) return true;
            if (!value.StartsWith('/')) value = "/" + value;
            if (value.Length > 1) value = value.TrimEnd('/');

            foreach (var exact in Exact)
            {
                if (string.Equals(value, exact, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            foreach (var prefix in Prefixes)
            {
                if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
