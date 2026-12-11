using Microsoft.Extensions.Caching.Memory;
using Npgsql;

namespace appointza.Utils
{
    /// <summary>
    /// Allowlist for browser CORS origins (apex, www, *.appointza.com, Capacitor, localhost, verified custom domains).
    /// Registered as a singleton; <see cref="Current"/> is set after <c>app.Build()</c> for the CORS policy callback.
    /// </summary>
    public sealed class CorsOriginChecker
    {
        private const string CustomDomainCacheKey = "cors:verified-custom-domains";
        private static readonly TimeSpan CustomDomainCacheTtl = TimeSpan.FromSeconds(60);

        private static readonly HashSet<string> ExactOrigins = new(StringComparer.OrdinalIgnoreCase)
        {
            "https://appointza.com",
            "https://www.appointza.com",
            "capacitor://localhost",
            "https://localhost",
            "http://localhost",
            "ionic://localhost",
        };

        private readonly IMemoryCache _cache;
        private readonly string? _connectionString;
        private readonly HashSet<string> _extraOrigins;
        private readonly HashSet<string> _allowedHosts;

        /// <summary>Set after Build so SetIsOriginAllowed can resolve without BuildServiceProvider at registration.</summary>
        public static CorsOriginChecker? Current { get; set; }

        public CorsOriginChecker(
            IConfiguration configuration,
            IMemoryCache cache,
            IHostEnvironment environment)
        {
            _ = environment;
            _cache = cache;
            _connectionString = configuration
                .GetSection("ApplicationSettings")["postgresqlconnection"];

            _extraOrigins = new HashSet<string>(
                configuration.GetSection("Cors:ExtraOrigins").Get<string[]>() ?? Array.Empty<string>(),
                StringComparer.OrdinalIgnoreCase);

            _allowedHosts = new HashSet<string>(
                configuration.GetSection("Cors:AllowedHosts").Get<string[]>() ?? Array.Empty<string>(),
                StringComparer.OrdinalIgnoreCase);
        }

        public bool IsAllowed(string? origin)
        {
            if (string.IsNullOrWhiteSpace(origin) ||
                string.Equals(origin, "null", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri))
                return false;

            var normalized = origin.TrimEnd('/');

            if (ExactOrigins.Contains(normalized) || ExactOrigins.Contains(origin))
                return true;

            if (_extraOrigins.Contains(normalized) || _extraOrigins.Contains(origin))
                return true;

            var host = uri.Host;
            if (string.IsNullOrWhiteSpace(host))
                return false;

            // Capacitor / Ionic / localhost with optional ports
            if (IsLocalDevOrigin(uri))
                return true;

            // Production-style hosts require HTTPS
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
                return false;

            // Exact apex already covered; subdomain of appointza.com only (not evilappointza.com)
            if (host.EndsWith(".appointza.com", StringComparison.OrdinalIgnoreCase) &&
                host.Length > ".appointza.com".Length)
            {
                return true;
            }

            if (_allowedHosts.Contains(host))
                return true;

            if (IsVerifiedCustomDomain(host))
                return true;

            return false;
        }

        private static bool IsLocalDevOrigin(Uri uri)
        {
            var scheme = uri.Scheme;
            var host = uri.Host;

            var isCapacitorScheme =
                string.Equals(scheme, "capacitor", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(scheme, "ionic", StringComparison.OrdinalIgnoreCase);

            if (isCapacitorScheme &&
                (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(host, "127.0.0.1", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            var isHttp =
                string.Equals(scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);

            if (!isHttp)
                return false;

            if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(host, "127.0.0.1", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            // http://*.localhost[:port]
            if (host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
                return true;

            return false;
        }

        private bool IsVerifiedCustomDomain(string host)
        {
            try
            {
                var hosts = _cache.GetOrCreate(CustomDomainCacheKey, entry =>
                {
                    entry.AbsoluteExpirationRelativeToNow = CustomDomainCacheTtl;
                    return LoadVerifiedCustomHosts();
                });

                if (hosts == null || hosts.Count == 0)
                    return false;

                if (hosts.Contains(host))
                    return true;

                // Allow www.{host} when apex is verified (and vice versa via normalized storage)
                if (host.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
                {
                    var apex = host[4..];
                    return hosts.Contains(apex);
                }

                return hosts.Contains("www." + host);
            }
            catch
            {
                return false;
            }
        }

        private HashSet<string> LoadVerifiedCustomHosts()
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(_connectionString))
                return result;

            try
            {
                using var conn = new NpgsqlConnection(_connectionString);
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
SELECT DISTINCT customurl
FROM organisationlocation
WHERE isactive
  AND isverified
  AND customurl IS NOT NULL
  AND TRIM(customurl) <> '';";

                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    var raw = reader.IsDBNull(0) ? null : reader.GetString(0);
                    if (string.IsNullOrWhiteSpace(raw))
                        continue;

                    foreach (var h in ExtractHostnameCandidates(raw))
                        result.Add(h);
                }
            }
            catch
            {
                // DB may be unavailable at startup; fail closed for custom domains only
            }

            return result;
        }

        /// <summary>
        /// customurl may be a booking slug or a hostname. Only treat values that look like a hostname
        /// (contain a '.' and are not just a path/slug) as custom domains.
        /// </summary>
        public static IEnumerable<string> ExtractHostnameCandidates(string customurl)
        {
            var value = customurl.Trim();
            if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                if (Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
                    !string.IsNullOrWhiteSpace(uri.Host) &&
                    LooksLikeHostname(uri.Host))
                {
                    yield return uri.Host.ToLowerInvariant();
                }
                yield break;
            }

            // Strip path / trailing slash
            var hostPart = value.Split('/')[0].Split(':')[0].Trim().ToLowerInvariant();
            if (!LooksLikeHostname(hostPart))
                yield break;

            yield return hostPart;
        }

        private static bool LooksLikeHostname(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return false;
            // Slugs like "napz" have no dot; hostnames need at least one.
            if (!value.Contains('.'))
                return false;
            if (value.Contains(' ') || value.Contains('@'))
                return false;
            return true;
        }
    }
}
