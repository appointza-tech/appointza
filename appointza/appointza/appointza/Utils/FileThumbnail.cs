using System.Collections.Concurrent;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace appointza.Utils
{
    /// <summary>Creates and caches smaller JPEG versions of uploaded images.</summary>
    public static class FileThumbnail
    {
        public const int ListWidth = 400;
        public const int DetailWidth = 960;
        public const int AutoOptimizeThresholdBytes = 350_000;

        private const int MaxCacheEntries = 200;
        private const long MaxPixels = 40_000_000;
        private static readonly ConcurrentDictionary<string, byte[]> Cache = new();
        private static readonly SemaphoreSlim Gate = new(2, 2);

        /// <summary>Only two sizes are produced so callers cannot fill the cache with arbitrary variants.</summary>
        public static int NormalizeWidth(int requested) => requested <= ListWidth ? ListWidth : DetailWidth;

        public static bool IsResizable(string? type)
        {
            var t = (type ?? "").Trim().TrimStart('.').ToLowerInvariant();
            return t is "png" or "jpg" or "jpeg" or "image/png" or "image/jpeg";
        }

        public static async Task<byte[]?> GetAsync(long id, int version, string? type, byte[] content, int requestedWidth)
        {
            if (content.Length == 0 || !IsResizable(type)) return null;
            var width = NormalizeWidth(requestedWidth);
            var key = $"{id}:{version}:{content.Length}:{width}";
            if (Cache.TryGetValue(key, out var cached)) return cached;

            await Gate.WaitAsync();
            try
            {
                if (Cache.TryGetValue(key, out cached)) return cached;
                var resized = Create(content, width);
                if (resized == null) return null;
                if (Cache.Count >= MaxCacheEntries) Cache.Clear();
                Cache[key] = resized;
                return resized;
            }
            finally
            {
                Gate.Release();
            }
        }

        public static byte[]? Create(byte[] content, int width)
        {
            try
            {
                var info = Image.Identify(content);
                if (info == null || (long)info.Width * info.Height > MaxPixels) return null;

                using var image = Image.Load<Rgba32>(content);
                image.Mutate(ctx =>
                {
                    ctx.AutoOrient();
                    var scale = Math.Min(1.0, (double)width / Math.Max(image.Width, image.Height));
                    if (scale < 1.0)
                    {
                        var w = Math.Max(1, (int)Math.Round(image.Width * scale));
                        var h = Math.Max(1, (int)Math.Round(image.Height * scale));
                        ctx.Resize(w, h);
                    }
                    ctx.BackgroundColor(Color.White);
                });

                using var output = new MemoryStream();
                image.Save(output, new JpegEncoder { Quality = 78 });
                var bytes = output.ToArray();
                return bytes.Length > 0 && bytes.Length < content.Length ? bytes : null;
            }
            catch
            {
                // Unsupported or corrupt image: serve the original file.
                return null;
            }
        }
    }
}
