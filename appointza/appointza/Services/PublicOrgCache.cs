using Microsoft.Extensions.Caching.Memory;

namespace appointza.Services
{
    /// <summary>
    /// Short-TTL in-process cache for public organisation/booking page lookups.
    /// In-process cache for public organisation and subdomain lookups.
    /// </summary>
    public class PublicOrgCache
    {
        public static readonly TimeSpan DefaultTtl = TimeSpan.FromSeconds(60);
        private readonly IMemoryCache _memory;

        public PublicOrgCache(IMemoryCache memory)
        {
            _memory = memory;
        }

        public static string SlugKey(string slug) => "public-org:slug:" + (slug ?? "").Trim().ToLowerInvariant();
        public static string OrgKey(long organisationId) => "public-org:id:" + organisationId;
        public static string SiteKey(string slug) => "public-site:slug:" + (slug ?? "").Trim().ToLowerInvariant();

        public Task<T?> GetAsync<T>(string key) where T : class
        {
            if (_memory.TryGetValue(key, out T? cached) && cached != null)
                return Task.FromResult<T?>(cached);
            return Task.FromResult<T?>(null);
        }

        public Task SetAsync<T>(string key, T value, TimeSpan? ttl = null) where T : class
        {
            _memory.Set(key, value, ttl ?? DefaultTtl);
            return Task.CompletedTask;
        }

        public Task InvalidateSlugAsync(string? slug)
        {
            if (string.IsNullOrWhiteSpace(slug)) return Task.CompletedTask;
            _memory.Remove(SlugKey(slug));
            _memory.Remove(SiteKey(slug));
            return Task.CompletedTask;
        }

        public Task InvalidateOrganisationAsync(long organisationId, string? slug = null)
        {
            if (organisationId > 0)
                _memory.Remove(OrgKey(organisationId));
            return InvalidateSlugAsync(slug);
        }
    }
}
