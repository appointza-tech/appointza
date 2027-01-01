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
        private readonly byte[]? _masterKey;
        private readonly byte[]? _derivedKey;
        private readonly string? _configurationError;

        public bool IsConfigured => _masterKey != null;

        public SocialTokenVault(
            IOptions<ApplicationEnvironment> appSettings,
            IHostEnvironment? environment = null)
        {
            try
            {
                _masterKey = LoadMasterKey(appSettings, environment);
                _derivedKey = DeriveKey(appSettings.Value?.jwtsecret);
            }
            catch (InvalidOperationException ex)
            {
                // Listing accounts does not need the key. Encryption and decryption still fail closed.
                _configurationError = ex.Message;
            }
        }

        public void EnsureConfigured()
        {
            _ = MasterKey;
        }

        private byte[] MasterKey =>
            _masterKey ?? throw new InvalidOperationException(_configurationError ?? "Salespilot token vault is not configured.");

        private static byte[] LoadMasterKey(
            IOptions<ApplicationEnvironment> appSettings,
            IHostEnvironment? environment)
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
                    var derived = DeriveKey(appSettings.Value?.jwtsecret);
                    if (derived != null) return derived;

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

            return SHA256.HashData(Encoding.UTF8.GetBytes(configured));
        }

        private static byte[]? DeriveKey(string? serverSecret)
        {
            var secret = serverSecret?.Trim();
            if (string.IsNullOrWhiteSpace(secret) ||
                string.Equals(secret, DevFallbackMasterKey, StringComparison.Ordinal))
                return null;

            return HKDF.DeriveKey(
                HashAlgorithmName.SHA256,
                Encoding.UTF8.GetBytes(secret),
                32,
                salt: Encoding.UTF8.GetBytes("appointza-salespilot-token-vault"),
                info: Encoding.UTF8.GetBytes("appointza-social-oauth-tokens-v1"));
        }

        public SocialEncryptedTokenRecord Encrypt(string accessToken, string? refreshToken)
        {
            EnsureConfigured();
            if (string.IsNullOrEmpty(accessToken))
                throw new ArgumentException("Access token is required.", nameof(accessToken));

            var dek = RandomNumberGenerator.GetBytes(32);
            try
            {
                return new SocialEncryptedTokenRecord
                {
                    AccessTokenEnc = EncryptWithKey(dek, accessToken),
                    RefreshTokenEnc = string.IsNullOrEmpty(refreshToken) ? null : EncryptWithKey(dek, refreshToken),
                    DekWrapped = EncryptWithKey(MasterKey, Convert.ToBase64String(dek)),
                };
            }
            finally
            {
                CryptographicOperations.ZeroMemory(dek);
            }
        }

        public SocialTokenSet Decrypt(byte[] accessTokenEnc, byte[]? refreshTokenEnc, byte[] dekWrapped)
        {
            string dekB64;
            try
            {
                dekB64 = DecryptWithKey(MasterKey, dekWrapped);
            }
            catch (CryptographicException) when (_derivedKey != null)
            {
                // Allow tokens saved with the derived key to remain readable after a dedicated key is added.
                dekB64 = DecryptWithKey(_derivedKey, dekWrapped);
            }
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
