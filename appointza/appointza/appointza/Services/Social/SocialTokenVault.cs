using System.Security.Cryptography;
using System.Text;
using appointza.Models;
using appointza.Utils;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace appointza.Services
{
    /// <summary>
    /// Envelope encryption for social OAuth tokens. Each record gets a random AES-GCM
    /// data key; the DEK is wrapped with the configured master key. Raw tokens are never
    /// returned from APIs or written to logs.
    /// </summary>
    public class SocialTokenVault
    {
        public const string DevFallbackMasterKey = "appointza-dev-salespilot-token-master-key";
        private readonly byte[] _masterKey;

        public SocialTokenVault(
            IOptions<ApplicationEnvironment> appSettings,
            IHostEnvironment? environment = null)
        {
            var configured = appSettings.Value?.salespilot?.token_master_key?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(configured))
                configured = Environment.GetEnvironmentVariable("SALESPILOT_TOKEN_MASTER_KEY")?.Trim() ?? "";

            var envName = environment?.EnvironmentName
                          ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
                          ?? "Production";
            var allowFallback =
                string.Equals(envName, Environments.Development, StringComparison.OrdinalIgnoreCase)
                || string.Equals(envName, "Testing", StringComparison.OrdinalIgnoreCase);

            if (string.IsNullOrWhiteSpace(configured))
            {
                if (!allowFallback)
                {
                    throw new InvalidOperationException(
                        "Salespilot token vault is not configured. Set ApplicationSettings:salespilot:token_master_key " +
                        "or the SALESPILOT_TOKEN_MASTER_KEY environment variable to a long random secret before storing social OAuth tokens.");
                }
                configured = DevFallbackMasterKey;
            }
            else if (!allowFallback && string.Equals(configured, DevFallbackMasterKey, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "Salespilot token_master_key must not use the development default outside Development/Testing.");
            }

            _masterKey = SHA256.HashData(Encoding.UTF8.GetBytes(configured));
        }

        public SocialEncryptedTokenRecord Encrypt(string accessToken, string? refreshToken)
        {
            if (string.IsNullOrEmpty(accessToken))
                throw new ArgumentException("Access token is required.", nameof(accessToken));

            var dek = RandomNumberGenerator.GetBytes(32);
            try
            {
                return new SocialEncryptedTokenRecord
                {
                    AccessTokenEnc = EncryptWithKey(dek, accessToken),
                    RefreshTokenEnc = string.IsNullOrEmpty(refreshToken) ? null : EncryptWithKey(dek, refreshToken),
                    DekWrapped = EncryptWithKey(_masterKey, Convert.ToBase64String(dek)),
                };
            }
            finally
            {
                CryptographicOperations.ZeroMemory(dek);
            }
        }

        public SocialTokenSet Decrypt(byte[] accessTokenEnc, byte[]? refreshTokenEnc, byte[] dekWrapped)
        {
            var dekB64 = DecryptWithKey(_masterKey, dekWrapped);
            var dek = Convert.FromBase64String(dekB64);
            try
            {
                return new SocialTokenSet
                {
                    AccessToken = DecryptWithKey(dek, accessTokenEnc),
                    RefreshToken = refreshTokenEnc == null || refreshTokenEnc.Length == 0
                        ? null
                        : DecryptWithKey(dek, refreshTokenEnc),
                };
            }
            finally
            {
                CryptographicOperations.ZeroMemory(dek);
            }
        }

        private static byte[] EncryptWithKey(byte[] key, string plaintext)
        {
            var nonce = RandomNumberGenerator.GetBytes(12);
            var plainBytes = Encoding.UTF8.GetBytes(plaintext);
            var cipherBytes = new byte[plainBytes.Length];
            var tag = new byte[16];
            using (var aes = new AesGcm(key, 16))
            {
                aes.Encrypt(nonce, plainBytes, cipherBytes, tag);
            }

            var payload = new byte[nonce.Length + tag.Length + cipherBytes.Length];
            Buffer.BlockCopy(nonce, 0, payload, 0, nonce.Length);
            Buffer.BlockCopy(tag, 0, payload, nonce.Length, tag.Length);
            Buffer.BlockCopy(cipherBytes, 0, payload, nonce.Length + tag.Length, cipherBytes.Length);
            return payload;
        }

        private static string DecryptWithKey(byte[] key, byte[] payload)
        {
            if (payload.Length < 28)
                throw new InvalidOperationException("Invalid encrypted social token payload.");

            var nonce = payload.AsSpan(0, 12);
            var tag = payload.AsSpan(12, 16);
            var cipherBytes = payload.AsSpan(28);
            var plainBytes = new byte[cipherBytes.Length];
            using (var aes = new AesGcm(key, 16))
            {
                aes.Decrypt(nonce, cipherBytes, tag, plainBytes);
            }
            return Encoding.UTF8.GetString(plainBytes);
        }
    }
}
