using System.Security.Cryptography;
using Microsoft.Extensions.Caching.Memory;

namespace appointza.Utils
{
    /// <summary>
    /// Cryptographic OTP codes, single-use tracking, and send/verify rate limits.
    /// State is per process (memory cache); expiry is also stored on the user row.
    /// </summary>
    public static class OtpGuard
    {
        public const int MaxFailedAttempts = 5;
        public const int MaxSendsPerWindow = 5;
        public static readonly TimeSpan SendWindow = TimeSpan.FromMinutes(15);
        public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(5);

        public static string CreateCode()
        {
            return RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        }

        public static bool TryBeginSend(IMemoryCache cache, string mobile, string? remoteIp, DateTime utcNow)
        {
            var key = Normalize(mobile);
            if (key.Length < 10) return false;
            if (!TryIncrement(cache, "otp-send:" + key, MaxSendsPerWindow, SendWindow, utcNow))
            {
                return false;
            }

            var ip = (remoteIp ?? "").Trim();
            if (ip.Length > 0 && !TryIncrement(cache, "otp-send-ip:" + ip, MaxSendsPerWindow * 4, SendWindow, utcNow))
            {
                return false;
            }

            return true;
        }

        public static bool IsLocked(IMemoryCache cache, string mobile)
        {
            return cache.TryGetValue(FailKey(mobile), out int count) && count >= MaxFailedAttempts;
        }

        /// <summary>Returns true when this failure locks the code.</summary>
        public static bool RegisterFailure(IMemoryCache cache, string mobile, DateTime utcNow)
        {
            var key = FailKey(mobile);
            var count = cache.TryGetValue(key, out int existing) ? existing + 1 : 1;
            cache.Set(key, count, utcNow.Add(CodeLifetime));
            return count >= MaxFailedAttempts;
        }

        public static void Clear(IMemoryCache cache, string mobile)
        {
            cache.Remove(FailKey(mobile));
        }

        static bool TryIncrement(IMemoryCache cache, string key, int max, TimeSpan window, DateTime utcNow)
        {
            var count = cache.TryGetValue(key, out int existing) ? existing : 0;
            if (count >= max) return false;
            cache.Set(key, count + 1, utcNow.Add(window));
            return true;
        }

        static string FailKey(string mobile) => "otp-fail:" + Normalize(mobile);

        static string Normalize(string? mobile)
        {
            if (string.IsNullOrWhiteSpace(mobile)) return "";
            var digits = new string(mobile.Where(char.IsDigit).ToArray());
            return digits.Length > 10 ? digits[^10..] : digits;
        }
    }
}
