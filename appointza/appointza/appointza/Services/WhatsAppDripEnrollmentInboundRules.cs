using appointza.Models;

namespace appointza.Services
{
    /// <summary>Unit-testable inbound webhook rules for drip enrollment auto-stop.</summary>
    public static class WhatsAppDripEnrollmentInboundRules
    {
        public static bool ShouldStopSending(string? enrollmentStatus) =>
            !string.Equals(enrollmentStatus, WhatsAppDripEnrollmentStatuses.Active, StringComparison.OrdinalIgnoreCase);

        public static string StatusForInbound(bool isStopKeyword) =>
            isStopKeyword
                ? WhatsAppDripEnrollmentStatuses.OptedOut
                : WhatsAppDripEnrollmentStatuses.Replied;
    }
}