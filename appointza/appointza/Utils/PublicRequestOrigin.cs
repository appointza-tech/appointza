namespace appointza.Utils
{
    /// <summary>
    /// Browser-facing origin for generated links. TLS often terminates at nginx, so
    /// Request.Scheme can be http even when the visitor used https.
    /// </summary>
    public static class PublicRequestOrigin
    {
        public static string From(HttpRequest request)
        {
            var host = request.Host.Value ?? "";
            return $"{Scheme(request)}://{host}";
        }

        public static string Scheme(HttpRequest request)
        {
            var forwarded = request.Headers["X-Forwarded-Proto"].ToString();
            if (!string.IsNullOrWhiteSpace(forwarded))
            {
                var first = forwarded.Split(',')[0].Trim();
                if (first.Equals("https", StringComparison.OrdinalIgnoreCase))
                    return "https";
                if (first.Equals("http", StringComparison.OrdinalIgnoreCase) && !IsPublicAppointzaHost(request.Host.Host))
                    return "http";
            }

            if (request.IsHttps)
                return "https";

            if (IsPublicAppointzaHost(request.Host.Host))
                return "https";

            return string.IsNullOrWhiteSpace(request.Scheme) ? "https" : request.Scheme;
        }

        public static bool IsPublicAppointzaHost(string? host)
        {
            if (string.IsNullOrWhiteSpace(host))
                return false;

            var value = host.Trim().ToLowerInvariant();
            return value == "appointza.com"
                || value == "www.appointza.com"
                || value.EndsWith(".appointza.com", StringComparison.Ordinal);
        }
    }
}
