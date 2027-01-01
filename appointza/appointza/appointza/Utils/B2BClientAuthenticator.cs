using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace appointza.Utils
{
    public static class B2BClientAuthenticator
    {
        static readonly (string Id, string Secret)[] Blocked =
        {
            ("appointza-client", "appointza-secret"),
            ("latrexa-client", "latrexa-secret"),
            ("campusza-client", "campusza-secret"),
        };

        public static bool IsBlockedDemo(string? clientId, string? clientSecret)
        {
            foreach (var pair in Blocked)
            {
                if (FixedEquals(pair.Id, clientId) && FixedEquals(pair.Secret, clientSecret))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool Validate(IConfiguration configuration, string? clientId, string? clientSecret)
        {
            if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
            {
                return false;
            }

            if (IsBlockedDemo(clientId, clientSecret))
            {
                return false;
            }

            var clients = configuration.GetSection("ApplicationSettings:B2BAuth:Clients").GetChildren();
            foreach (var client in clients)
            {
                var id = client["ClientId"];
                var secret = client["ClientSecret"];
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(secret))
                {
                    continue;
                }

                if (IsBlockedDemo(id, secret))
                {
                    continue;
                }

                if (FixedEquals(id, clientId) && FixedEquals(secret, clientSecret))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool FixedEquals(string? left, string? right)
        {
            var a = Encoding.UTF8.GetBytes(left ?? "");
            var b = Encoding.UTF8.GetBytes(right ?? "");
            return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
        }
    }
}
