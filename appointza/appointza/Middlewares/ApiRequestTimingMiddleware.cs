using System.Diagnostics;
using System.Globalization;
using System.Text;
using appointza.Utils;

namespace appointza.Middlewares
{
    /// <summary>
    /// Request/response/endpoint timing middleware:
    /// - Adds Server-Timing header on /api requests
    /// - Logs every backend/API request, response, matched endpoint, and timing to Logs/api-req-res-yyyyMMdd.log
    /// - Emits a warning log when an API request exceeds WarnThresholdMs
    /// </summary>
    public sealed class ApiRequestTimingMiddleware
    {
        public const int WarnThresholdMs = 1000;
        private const int MaxBufferedRequestBytes = 64 * 1024;
        private const int MaxCapturedResponseBytes = 64 * 1024;

        private static readonly string[] StaticExtensions =
        [
            ".js", ".css", ".map", ".png", ".jpg", ".jpeg", ".gif", ".webp", ".svg", ".ico", ".woff", ".woff2", ".ttf", ".eot"
        ];

        private readonly RequestDelegate _next;
        private readonly ILogger<ApiRequestTimingMiddleware> _logger;
        private readonly RequestResponseFileLogger _fileLogger;

        public ApiRequestTimingMiddleware(
            RequestDelegate next,
            ILogger<ApiRequestTimingMiddleware> logger,
            RequestResponseFileLogger? fileLogger = null)
        {
            _next = next;
            _logger = logger;
            _fileLogger = fileLogger ?? new RequestResponseFileLogger();
        }

        public async Task Invoke(HttpContext context)
        {
            var path = context.Request.Path.Value ?? string.Empty;
            var isApiRequest = path.StartsWith("/api", StringComparison.OrdinalIgnoreCase);
            var shouldLogFile = ShouldLogRequest(context, path, isApiRequest);

            if (!isApiRequest && !shouldLogFile)
            {
                await _next(context);
                return;
            }

            var sw = Stopwatch.StartNew();
            var timingAttached = false;

            void AttachServerTiming()
            {
                if (!isApiRequest || timingAttached || context.Response.Headers.ContainsKey("Server-Timing"))
                {
                    timingAttached = true;
                    return;
                }

                var dur = sw.Elapsed.TotalMilliseconds;
                context.Response.Headers["Server-Timing"] =
                    "app;dur=" + dur.ToString("0.0", CultureInfo.InvariantCulture);
                timingAttached = true;
            }

            if (isApiRequest)
            {
                context.Response.OnStarting(() =>
                {
                    AttachServerTiming();
                    return Task.CompletedTask;
                });
            }

            string? reqBodyPreview = null;
            if (shouldLogFile)
            {
                reqBodyPreview = await TryReadRequestBodyAsync(context.Request);
            }

            var originalResponseBody = context.Response.Body;
            CapturingResponseStream? capturingStream = null;
            if (shouldLogFile && !context.WebSockets.IsWebSocketRequest && !IsStreamingRequest(context.Request))
            {
                capturingStream = new CapturingResponseStream(originalResponseBody, MaxCapturedResponseBytes);
                context.Response.Body = capturingStream;
            }

            try
            {
                await _next(context);
            }
            finally
            {
                sw.Stop();
                if (isApiRequest && !context.Response.HasStarted)
                    AttachServerTiming();

                if (capturingStream != null)
                {
                    context.Response.Body = originalResponseBody;
                }

                var elapsedMs = sw.Elapsed.TotalMilliseconds;
                if (isApiRequest && elapsedMs >= WarnThresholdMs)
                {
                    _logger.LogWarning(
                        "Slow API {Method} {Path} status={StatusCode} elapsed_ms={ElapsedMs:0}",
                        context.Request.Method,
                        path,
                        context.Response.StatusCode,
                        elapsedMs);
                }

                if (shouldLogFile)
                {
                    var resBodyPreview = BuildResponsePreview(context.Response, capturingStream);
                    var endpointName = ResolveEndpointName(context);
                    var requestState = context.RequestServices?.GetService(typeof(RequestState)) as RequestState;
                    var pathAndQuery = path + (context.Request.QueryString.HasValue ? context.Request.QueryString.Value : "");

                    _fileLogger.WriteEntry(new RequestResponseLogEntry
                    {
                        TimestampUtc = DateTime.UtcNow,
                        Method = context.Request.Method,
                        PathAndQuery = pathAndQuery,
                        EndpointName = endpointName,
                        StatusCode = context.Response.StatusCode,
                        ElapsedMs = elapsedMs,
                        UserId = requestState?.usercontext?.userid ?? 0,
                        OrganisationId = requestState?.usercontext?.organisationid ?? 0,
                        ClientIp = context.Connection.RemoteIpAddress?.ToString(),
                        TraceId = Activity.Current?.Id ?? context.TraceIdentifier,
                        RequestBody = reqBodyPreview,
                        ResponseBody = resBodyPreview,
                    });
                }

                capturingStream?.Dispose();
            }
        }

        private static bool ShouldLogRequest(HttpContext context, string path, bool isApiRequest)
        {
            if (isApiRequest)
                return true;

            if (path.StartsWith("/assets/", StringComparison.OrdinalIgnoreCase))
                return false;

            foreach (var ext in StaticExtensions)
            {
                if (path.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            // Log non-static backend routes (controllers like /user/my-event-bookings, /health, /hubs, etc.)
            if (path.StartsWith("/health", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/hubs", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/user/", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/swagger", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return !string.Equals(context.Request.Method, HttpMethods.Get, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsStreamingRequest(HttpRequest request)
        {
            var accept = request.Headers.Accept.ToString();
            return accept.Contains("text/event-stream", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsTextLikeContentType(string? contentType)
        {
            if (string.IsNullOrWhiteSpace(contentType))
                return false;

            return contentType.Contains("application/json", StringComparison.OrdinalIgnoreCase)
                || contentType.Contains("application/problem+json", StringComparison.OrdinalIgnoreCase)
                || contentType.Contains("text/plain", StringComparison.OrdinalIgnoreCase)
                || contentType.Contains("application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase)
                || contentType.Contains("application/xml", StringComparison.OrdinalIgnoreCase)
                || contentType.Contains("text/xml", StringComparison.OrdinalIgnoreCase);
        }

        private static async Task<string?> TryReadRequestBodyAsync(HttpRequest request)
        {
            try
            {
                if (request.ContentLength == 0 || !IsTextLikeContentType(request.ContentType))
                    return null;

                if (request.ContentLength is > MaxBufferedRequestBytes)
                    return $"[body {request.ContentLength} bytes]";

                request.EnableBuffering();
                if (!request.Body.CanSeek)
                    return null;

                request.Body.Position = 0;
                var buffer = new byte[MaxBufferedRequestBytes];
                int totalRead = 0;
                while (totalRead < buffer.Length)
                {
                    var read = await request.Body.ReadAsync(buffer.AsMemory(totalRead, buffer.Length - totalRead));
                    if (read == 0) break;
                    totalRead += read;
                }
                request.Body.Position = 0;

                if (totalRead == 0)
                    return null;

                var text = Encoding.UTF8.GetString(buffer, 0, totalRead);
                return RequestResponseFileLogger.SanitizeAndTruncateBody(text);
            }
            catch
            {
                return null;
            }
        }

        private static string? BuildResponsePreview(HttpResponse response, CapturingResponseStream? stream)
        {
            if (stream == null || stream.TotalBytes == 0)
                return null;

            if (!IsTextLikeContentType(response.ContentType))
                return $"[non-text {response.ContentType ?? "unknown"} bytes={stream.TotalBytes}]";

            var raw = stream.GetCapturedText();
            var sanitized = RequestResponseFileLogger.SanitizeAndTruncateBody(raw);
            if (stream.TotalBytes > MaxCapturedResponseBytes)
            {
                return $"{sanitized} [total_bytes={stream.TotalBytes}]";
            }
            return sanitized;
        }

        private static string? ResolveEndpointName(HttpContext context)
        {
            var endpoint = context.GetEndpoint();
            if (endpoint == null)
                return null;

            if (endpoint is RouteEndpoint routeEndpoint)
                return routeEndpoint.RoutePattern.RawText ?? endpoint.DisplayName;

            return endpoint.DisplayName;
        }

        /// <summary>
        /// Pass-through stream wrapper that forwards every write directly to the underlying response stream
        /// while capturing up to maxCaptureBytes for logging. Preserves streaming &amp; avoids buffering large responses.
        /// </summary>
        private sealed class CapturingResponseStream : Stream
        {
            private readonly Stream _inner;
            private readonly int _maxCaptureBytes;
            private readonly MemoryStream _captured = new();

            public CapturingResponseStream(Stream inner, int maxCaptureBytes)
            {
                _inner = inner;
                _maxCaptureBytes = maxCaptureBytes;
            }

            public long TotalBytes { get; private set; }

            public string GetCapturedText() => Encoding.UTF8.GetString(_captured.ToArray());

            public override bool CanRead => false;
            public override bool CanSeek => false;
            public override bool CanWrite => _inner.CanWrite;
            public override long Length => _inner.Length;
            public override long Position
            {
                get => _inner.Position;
                set => _inner.Position = value;
            }

            public override void Flush() => _inner.Flush();
            public override Task FlushAsync(CancellationToken cancellationToken) => _inner.FlushAsync(cancellationToken);

            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => _inner.SetLength(value);

            public override void Write(byte[] buffer, int offset, int count)
            {
                CaptureBytes(buffer.AsSpan(offset, count));
                _inner.Write(buffer, offset, count);
            }

            public override void Write(ReadOnlySpan<byte> buffer)
            {
                CaptureBytes(buffer);
                _inner.Write(buffer);
            }

            public override async Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            {
                CaptureBytes(buffer.AsSpan(offset, count));
                await _inner.WriteAsync(buffer.AsMemory(offset, count), cancellationToken);
            }

            public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
            {
                CaptureBytes(buffer.Span);
                await _inner.WriteAsync(buffer, cancellationToken);
            }

            private void CaptureBytes(ReadOnlySpan<byte> span)
            {
                TotalBytes += span.Length;
                var remaining = _maxCaptureBytes - (int)_captured.Length;
                if (remaining > 0 && span.Length > 0)
                {
                    _captured.Write(span.Slice(0, Math.Min(remaining, span.Length)));
                }
            }
        }
    }
}
