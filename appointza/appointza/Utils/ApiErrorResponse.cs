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

        /// <summary>
        /// True for intentional validation / business errors that are safe to show clients.
        /// False for framework/DB/runtime failures — those must use a generic fallback.
        /// </summary>
        public static bool IsClientFacing(Exception ex)
        {
            if (ex is AppException) return true;
            if (ex is ArgumentException or ArgumentNullException or ArgumentOutOfRangeException) return true;
            if (ex is InvalidOperationException) return true;
            if (ex is UnauthorizedAccessException) return true;
            if (ex is KeyNotFoundException) return true;

            // Services often throw plain Exception("Human message.") for validation.
            if (ex.GetType() == typeof(Exception))
            {
                var m = ex.Message ?? "";
                if (m.Length is > 0 and <= 280
                    && !LooksLikeFrameworkMessage(m))
                    return true;
            }

            return false;
        }

        public static string MessageOrSafe(Exception ex, string fallback) =>
            IsClientFacing(ex) ? (ex.Message ?? fallback) : fallback;

        /// <summary>CRM-style { success, message } (+ title/traceId) from a caught exception.</summary>
        public static object FromCaught(Exception ex, string fallback, HttpContext? ctx = null)
        {
            var message = MessageOrSafe(ex, fallback);
            return new { success = false, message, title = message, traceId = TraceId(ctx) };
        }

        static bool LooksLikeFrameworkMessage(string m) =>
            m.Contains("Object reference", StringComparison.OrdinalIgnoreCase)
            || m.Contains("NullReference", StringComparison.OrdinalIgnoreCase)
            || m.Contains("SqlException", StringComparison.OrdinalIgnoreCase)
            || m.Contains("Npgsql", StringComparison.OrdinalIgnoreCase)
            || m.Contains("Timeout expired", StringComparison.OrdinalIgnoreCase)
            || m.Contains("A command is already in progress", StringComparison.OrdinalIgnoreCase)
            || m.Contains(" at ")
            || m.Contains("Exception of type", StringComparison.OrdinalIgnoreCase);
    }
}
