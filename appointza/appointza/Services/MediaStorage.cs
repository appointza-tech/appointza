using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using appointza.Utils;
using Microsoft.Extensions.Options;

namespace appointza.Services
{
    public class MediaStoragePutResult
    {
        public string StorageKey { get; set; } = "";
        public string PublicUrl { get; set; } = "";
        public bool UsedObjectStorage { get; set; }
    }

    public interface IMediaStorageProvider
    {
        bool IsObjectStorageEnabled { get; }
        Task<MediaStoragePutResult> PutAsync(string key, byte[] content, string contentType, CancellationToken ct = default);
        Task<byte[]?> GetAsync(string key, CancellationToken ct = default);
        string? TryGetPublicUrl(string key);
    }

    public class LocalMediaStorageProvider : IMediaStorageProvider
    {
        public bool IsObjectStorageEnabled => false;

        public Task<MediaStoragePutResult> PutAsync(string key, byte[] content, string contentType, CancellationToken ct = default) =>
            Task.FromResult(new MediaStoragePutResult
            {
                StorageKey = key,
                PublicUrl = "",
                UsedObjectStorage = false,
            });

        public Task<byte[]?> GetAsync(string key, CancellationToken ct = default) =>
            Task.FromResult<byte[]?>(null);

        public string? TryGetPublicUrl(string key) => null;
    }

    public class S3CompatibleMediaStorageProvider : IMediaStorageProvider
    {
        private readonly ApplicationEnvironmentMediaStorage _config;
        private readonly IAmazonS3 _client;
        private readonly ILogger<S3CompatibleMediaStorageProvider> _logger;

        public S3CompatibleMediaStorageProvider(
            ApplicationEnvironmentMediaStorage config,
            ILogger<S3CompatibleMediaStorageProvider> logger,
            IAmazonS3? client = null)
        {
            _config = config;
            _logger = logger;
            _client = client ?? CreateClient(config);
        }

        public bool IsObjectStorageEnabled => true;

        public async Task<MediaStoragePutResult> PutAsync(string key, byte[] content, string contentType, CancellationToken ct = default)
        {
            var objectKey = CombinePrefix(key);
            using var stream = new MemoryStream(content);
            var req = new PutObjectRequest
            {
                BucketName = _config.bucket,
                Key = objectKey,
                InputStream = stream,
                ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType,
                AutoCloseStream = false,
            };
            await _client.PutObjectAsync(req, ct);
            return new MediaStoragePutResult
            {
                StorageKey = objectKey,
                PublicUrl = TryGetPublicUrl(objectKey) ?? "",
                UsedObjectStorage = true,
            };
        }

        public async Task<byte[]?> GetAsync(string key, CancellationToken ct = default)
        {
            try
            {
                using var resp = await _client.GetObjectAsync(_config.bucket, CombinePrefix(key), ct);
                using var ms = new MemoryStream();
                await resp.ResponseStream.CopyToAsync(ms, ct);
                return ms.ToArray();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Object storage read failed for {Key}", key);
                return null;
            }
        }

        public string? TryGetPublicUrl(string key)
        {
            var baseUrl = (_config.public_base_url ?? "").Trim().TrimEnd('/');
            if (string.IsNullOrWhiteSpace(baseUrl)) return null;
            return baseUrl + "/" + CombinePrefix(key).TrimStart('/');
        }

        private string CombinePrefix(string key)
        {
            var prefix = (_config.path_prefix ?? "").Trim().Trim('/');
            var clean = (key ?? "").Trim().TrimStart('/');
            return string.IsNullOrEmpty(prefix) ? clean : prefix + "/" + clean;
        }

        public static bool IsConfigured(ApplicationEnvironmentMediaStorage? config) =>
            config != null
            && !string.IsNullOrWhiteSpace(config.bucket)
            && !string.IsNullOrWhiteSpace(config.access_key)
            && !string.IsNullOrWhiteSpace(config.secret_key)
            && (!string.IsNullOrWhiteSpace(config.endpoint) || !string.IsNullOrWhiteSpace(config.region));

        private static IAmazonS3 CreateClient(ApplicationEnvironmentMediaStorage config)
        {
            var credentials = new BasicAWSCredentials(config.access_key, config.secret_key);
            if (!string.IsNullOrWhiteSpace(config.endpoint))
            {
                var s3Config = new AmazonS3Config
                {
                    ServiceURL = config.endpoint,
                    ForcePathStyle = true,
                    AuthenticationRegion = string.IsNullOrWhiteSpace(config.region) ? "auto" : config.region,
                };
                return new AmazonS3Client(credentials, s3Config);
            }

            var region = RegionEndpoint.GetBySystemName(string.IsNullOrWhiteSpace(config.region) ? "ap-south-1" : config.region);
            return new AmazonS3Client(credentials, region);
        }
    }

    public static class MediaStorageFactory
    {
        public static IMediaStorageProvider Create(ApplicationEnvironment env, ILoggerFactory loggerFactory)
        {
            var media = env.media_storage ?? new ApplicationEnvironmentMediaStorage();
            if (S3CompatibleMediaStorageProvider.IsConfigured(media))
            {
                return new S3CompatibleMediaStorageProvider(media, loggerFactory.CreateLogger<S3CompatibleMediaStorageProvider>());
            }

            var legacy = env.awss3config;
            if (legacy?.iss3enabled == true
                && !string.IsNullOrWhiteSpace(legacy.accesskey)
                && !string.IsNullOrWhiteSpace(legacy.secretaccesskey)
                && !string.IsNullOrWhiteSpace(legacy.bucketname))
            {
                var mapped = new ApplicationEnvironmentMediaStorage
                {
                    bucket = legacy.bucketname,
                    access_key = legacy.accesskey,
                    secret_key = legacy.secretaccesskey,
                    region = legacy.endpoint,
                    path_prefix = legacy.path,
                };
                if (S3CompatibleMediaStorageProvider.IsConfigured(mapped) || !string.IsNullOrWhiteSpace(mapped.region))
                {
                    return new S3CompatibleMediaStorageProvider(mapped, loggerFactory.CreateLogger<S3CompatibleMediaStorageProvider>());
                }
            }

            return new LocalMediaStorageProvider();
        }
    }
}
