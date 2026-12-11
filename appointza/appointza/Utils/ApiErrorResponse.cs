using System.Diagnostics;

namespace appointza.Utils
{
    /// <summary>Safe API error payloads that never include exception text in production responses.</summary>
    public static class ApiErrorResponse
    {
        public static string TraceId(HttpContext? ctx = null) =>
            Activity.Current?.Id ?? ctx?.TraceIdentifier ?? string.Empty;

        public static object Safe(string title, HttpContext? ctx = null) =>
            new { title, traceId = TraceId(ctx) };

        public static object Client(string message, HttpContext? ctx = null) =>
            new { title = message, message, traceId = TraceId(ctx) };

        public static object Client(string title, string message, HttpContext? ctx = null) =>
            new { title, message, traceId = TraceId(ctx) };
    }
}
