using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using appointza.Utils;
using Microsoft.Extensions.Options;

namespace appointza.Services
{
    public class SocialOAuthStatePayload
    {
        public long organisation_id { get; set; }
        public long user_id { get; set; }
        public string network { get; set; } = "";
        public string nonce { get; set; } = "";
        public long exp { get; set; }
        public string redirect_uri { get; set; } = "";
    }

    /// <summary>HMAC-signed OAuth state carrying org, user, network, and nonce.</summary>
    public class SocialOAuthState
    {
        private readonly byte[] _key;

        public SocialOAuthState(IOptions<ApplicationEnvironment> settings)
        {
            var material = settings.Value?.jwtsecret?.Trim();
            if (string.IsNullOrWhiteSpace(material))
                material = SocialTokenVault.DevFallbackMasterKey;
            _key = SHA256.HashData(Encoding.UTF8.GetBytes(material));
        }

        public string Sign(SocialOAuthStatePayload payload)
        {
            var json = JsonSerializer.Serialize(payload);
            var body = Base64Url(Encoding.UTF8.GetBytes(json));
            var sig = Base64Url(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(body)));
            return body + "." + sig;
        }

        public SocialOAuthStatePayload Verify(string state)
        {
            if (string.IsNullOrWhiteSpace(state) || !state.Contains('.'))
                throw new UnauthorizedAccessException("Invalid OAuth state.");
            var parts = state.Split('.', 2);
            var expected = Base64Url(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(parts[0])));
            if (!CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(expected),
                    Encoding.UTF8.GetBytes(parts[1])))
            {
                throw new UnauthorizedAccessException("OAuth state signature mismatch.");
            }

            var json = Encoding.UTF8.GetString(Base64UrlDecode(parts[0]));
            var payload = JsonSerializer.Deserialize<SocialOAuthStatePayload>(json)
                          ?? throw new UnauthorizedAccessException("OAuth state payload missing.");
            if (payload.exp < DateTimeOffset.UtcNow.ToUnixTimeSeconds())
                throw new UnauthorizedAccessException("OAuth state expired. Start the connect flow again.");
            if (payload.organisation_id <= 0 || payload.user_id <= 0)
                throw new UnauthorizedAccessException("OAuth state is missing organisation or user.");
            return payload;
        }

        private static string Base64Url(byte[] data) =>
            Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        private static byte[] Base64UrlDecode(string value)
        {
            var padded = value.Replace('-', '+').Replace('_', '/');
            switch (padded.Length % 4)
            {
                case 2: padded += "=="; break;
                case 3: padded += "="; break;
            }
            return Convert.FromBase64String(padded);
        }
    }
}
