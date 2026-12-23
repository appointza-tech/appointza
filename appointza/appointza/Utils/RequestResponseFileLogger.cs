using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace appointza.Utils
{
    /// <summary>
    /// Thread-safe daily rolling file logger for backend request, response, endpoint, and timing logs.
    /// Writes to &lt;AppContext.BaseDirectory&gt;/Logs/api-req-res-yyyyMMdd.log by default.
    /// </summary>
    public sealed class RequestResponseFileLogger
    {
        public const int DefaultMaxBodyPreviewChars = 4096;

        private static readonly TimeZoneInfo IstTimeZone = ResolveIstTimeZone();
        private static readonly HashSet<string> SensitiveKeys = new(StringComparer.OrdinalIgnoreCase)
        {
            "password",
            "passcode",
            "otp",
            "token",
            "accesstoken",
            "access_token",
            "refreshtoken",
            "refresh_token",
            "idtoken",
            "id_token",
            "secret",
            "api_secret",
            "key_secret",
            "client_secret",
            "authorization",
            "push_token",
            "pushtoken",
            "razorpay_signature",
            "mobile",
            "phone",
            "phone_number",
            "phonenumber",
            "mobilenumber",
            "mobile_number",
            "email",
            "guest_email",
            "customer_email",
            "name",
            "username",
            "guest_name",
            "customer_name",
            "owner_name",
        };

        private static readonly Regex SensitiveRegex = new(
            "(\"(?:password|passcode|otp|token|accesstoken|access_token|refreshtoken|refresh_token|idtoken|id_token|secret|api_secret|key_secret|client_secret|authorization|push_token|pushtoken|razorpay_signature|mobile|phone|phone_number|phonenumber|mobilenumber|mobile_number|email|guest_email|customer_email|name|username|guest_name|customer_name|owner_name)\"\\s*:\\s*\")([^\"]*)(\")",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private readonly string _logDirectory;
        private readonly object _writeLock = new();

        public RequestResponseFileLogger(string? logDirectory = null)
        {
            _logDirectory = string.IsNullOrWhiteSpace(logDirectory)
                ? Path.Combine(AppContext.BaseDirectory, "Logs")
                : logDirectory;
        }

        public string LogDirectory => _logDirectory;

        public string GetLogFilePath(DateTime? utcNow = null)
        {
            var istNow = TimeZoneInfo.ConvertTimeFromUtc(utcNow ?? DateTime.UtcNow, IstTimeZone);
            return Path.Combine(_logDirectory, $"api-req-res-{istNow:yyyyMMdd}.log");
        }

        public void WriteEntry(RequestResponseLogEntry entry)
        {
            try
            {
                var utcNow = entry.TimestampUtc == default ? DateTime.UtcNow : entry.TimestampUtc;
                var istNow = TimeZoneInfo.ConvertTimeFromUtc(utcNow, IstTimeZone);
                var filePath = GetLogFilePath(utcNow);

                var sb = new StringBuilder(512);
                sb.Append(istNow.ToString("yyyy-MM-dd HH:mm:ss.fff '+05:30'"));
                sb.Append(" | ").Append(entry.Method).Append(' ').Append(entry.PathAndQuery);
                sb.Append(" | status=").Append(entry.StatusCode);
                sb.Append(" | timing_ms=").Append(entry.ElapsedMs.ToString("0.0"));
                if (!string.IsNullOrWhiteSpace(entry.EndpointName))
                    sb.Append(" | endpoint=").Append(entry.EndpointName);
                if (entry.UserId > 0)
                    sb.Append(" | user_id=").Append(entry.UserId);
                if (entry.OrganisationId > 0)
                    sb.Append(" | org_id=").Append(entry.OrganisationId);
                if (!string.IsNullOrWhiteSpace(entry.ClientIp))
                    sb.Append(" | ip=").Append(entry.ClientIp);
                if (!string.IsNullOrWhiteSpace(entry.TraceId))
                    sb.Append(" | trace=").Append(entry.TraceId);

                if (!string.IsNullOrEmpty(entry.RequestBody))
                    sb.AppendLine().Append("  REQ: ").Append(entry.RequestBody);
                if (!string.IsNullOrEmpty(entry.ResponseBody))
                    sb.AppendLine().Append("  RES: ").Append(entry.ResponseBody);

                var line = sb.ToString();

                lock (_writeLock)
                {
                    Directory.CreateDirectory(_logDirectory);
                    File.AppendAllText(filePath, line + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch
            {
                // Logging must never break an API request.
            }
        }

        public static string SanitizeAndTruncateBody(string? raw, int maxChars = DefaultMaxBodyPreviewChars)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return string.Empty;

            var trimmed = raw.Trim();
            string sanitized;
            try
            {
                using var doc = JsonDocument.Parse(trimmed);
                sanitized = RedactJsonElement(doc.RootElement);
            }
            catch
            {
                sanitized = SensitiveRegex.Replace(trimmed, "$1***$3");
            }

            sanitized = sanitized.Replace("\r", " ").Replace("\n", " ");
            if (sanitized.Length > maxChars)
            {
                return sanitized.Substring(0, maxChars) + $"... [truncated total={sanitized.Length} chars]";
            }

            return sanitized;
        }

        private static string RedactJsonElement(JsonElement element)
        {
            using var ms = new MemoryStream();
            using (var writer = new Utf8JsonWriter(ms))
            {
                WriteRedacted(writer, element);
            }
            return Encoding.UTF8.GetString(ms.ToArray());
        }

        private static void WriteRedacted(Utf8JsonWriter writer, JsonElement element)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.Object:
                    writer.WriteStartObject();
                    foreach (var prop in element.EnumerateObject())
                    {
                        writer.WritePropertyName(prop.Name);
                        if (SensitiveKeys.Contains(prop.Name))
                        {
                            writer.WriteStringValue("***");
                        }
                        else
                        {
                            WriteRedacted(writer, prop.Value);
                        }
                    }
                    writer.WriteEndObject();
                    break;

                case JsonValueKind.Array:
                    writer.WriteStartArray();
                    foreach (var item in element.EnumerateArray())
                    {
                        WriteRedacted(writer, item);
                    }
                    writer.WriteEndArray();
                    break;

                default:
                    element.WriteTo(writer);
                    break;
            }
        }

        private static TimeZoneInfo ResolveIstTimeZone()
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
            }
            catch
            {
                try
                {
                    return TimeZoneInfo.FindSystemTimeZoneById("India Standard Time");
                }
                catch
                {
                    return TimeZoneInfo.CreateCustomTimeZone("IST", TimeSpan.FromHours(5.5), "IST", "IST");
                }
            }
        }
    }

    public sealed class RequestResponseLogEntry
    {
        public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
        public string Method { get; set; } = "";
        public string PathAndQuery { get; set; } = "";
        public string? EndpointName { get; set; }
        public int StatusCode { get; set; }
        public double ElapsedMs { get; set; }
        public long UserId { get; set; }
        public long OrganisationId { get; set; }
        public string? ClientIp { get; set; }
        public string? TraceId { get; set; }
        public string? RequestBody { get; set; }
        public string? ResponseBody { get; set; }
    }
}
