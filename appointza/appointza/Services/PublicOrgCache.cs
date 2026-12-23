using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;

namespace appointza.Services
{
    /// <summary>
    /// Short-TTL cache for public organisation/booking page lookups.
    /// Uses Redis when available and falls back to in-process memory.
    /// </summary>
    public class PublicOrgCache
    {
        public static readonly TimeSpan DefaultTtl = TimeSpan.FromSeconds(60);
        private readonly IDistributedCache? _distributed;
        private readonly IMemoryCache _memory;
        private readonly ILogger<PublicOrgCache> _logger;

        public PublicOrgCache(
            IMemoryCache memory,
            ILogger<PublicOrgCache> logger,
            IDistributedCache? distributed = null)
        {
            _memory = memory;
            _logger = logger;
            _distributed = distributed;
        }

        public static string SlugKey(string slug) => "public-org:slug:" + (slug ?? "").Trim().ToLowerInvariant();
        public static string OrgKey(long organisationId) => "public-org:id:" + organisationId;

        public async Task<T?> GetAsync<T>(string key) where T : class
        {
            if (_memory.TryGetValue(key, out T? cached) && cached != null)
                return cached;

            if (_distributed == null) return null;
            try
            {
                var bytes = await _distributed.GetAsync(key);
                if (bytes == null || bytes.Length == 0) return null;
                var value = JsonSerializer.Deserialize<T>(bytes);
                if (value != null)
                    _memory.Set(key, value, DefaultTtl);
                return value;
            }
            catch (Exception ex)
            {
                _logger.LogInformation(ex, "Public org Redis cache read failed; falling back to database.");
                return null;
            }
        }

        public async Task SetAsync<T>(string key, T value, TimeSpan? ttl = null) where T : class
        {
            var expiry = ttl ?? DefaultTtl;
            _memory.Set(key, value, expiry);
            if (_distributed == null) return;
            try
            {
                var bytes = JsonSerializer.SerializeToUtf8Bytes(value);
                await _distributed.SetAsync(key, bytes, new DistributedCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = expiry,
                });
            }
            catch (Exception ex)
            {
                _logger.LogInformation(ex, "Public org Redis cache write failed; memory cache still populated.");
            }
        }

        public async Task InvalidateSlugAsync(string? slug)
        {
            if (string.IsNullOrWhiteSpace(slug)) return;
            await RemoveAsync(SlugKey(slug));
        }

        public async Task InvalidateOrganisationAsync(long organisationId, string? slug = null)
        {
            if (organisationId > 0)
                await RemoveAsync(OrgKey(organisationId));
            await InvalidateSlugAsync(slug);
        }

        private async Task RemoveAsync(string key)
        {
            _memory.Remove(key);
            if (_distributed == null) return;
            try { await _distributed.RemoveAsync(key); }
            catch (Exception ex)
            {
                _logger.LogInformation(ex, "Public org Redis cache invalidation failed.");
            }
        }
    }
}
