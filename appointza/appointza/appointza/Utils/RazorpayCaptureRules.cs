namespace appointza.Utils
{
    public sealed class RazorpayCaptureFacts
    {
        public string PaymentStatus { get; init; } = "";
        public int PaymentAmountPaise { get; init; }
        public int OrderAmountPaise { get; init; }
        public string PaymentOrderId { get; init; } = "";
        public string RequestOrderId { get; init; } = "";
        public long NotesUserId { get; init; }
        public long NotesLocationId { get; init; }
        public long NotesAppointmentId { get; init; }
        public long NotesEventId { get; init; }
        public long AppointmentUserId { get; init; }
        public long AppointmentOrganisationId { get; init; }
        public long AppointmentLocationId { get; init; }
        public long AppointmentId { get; init; }
        public long CheckoutUserId { get; init; }
        public long CheckoutOrganisationId { get; init; }
        public long CheckoutLocationId { get; init; }
        public long CheckoutAppointmentId { get; init; }
        public long CheckoutEventId { get; init; }
        public int CheckoutAmountPaise { get; init; }
        public bool CheckoutFound { get; init; }
        public long EventBookingUserId { get; init; }
        public long EventBookingEventId { get; init; }
        public bool IsEventBooking { get; init; }
    }

    public static class RazorpayCaptureRules
    {
        public static string? RejectReason(RazorpayCaptureFacts facts)
        {
            if (facts == null) return "Payment could not be verified.";
            if (!string.Equals(facts.PaymentStatus, "captured", StringComparison.OrdinalIgnoreCase))
            {
                return "Payment is not captured.";
            }

            if (string.IsNullOrWhiteSpace(facts.RequestOrderId) ||
                !string.Equals(facts.PaymentOrderId, facts.RequestOrderId, StringComparison.Ordinal))
            {
                return "Payment does not belong to this order.";
            }

            if (facts.PaymentAmountPaise <= 0 ||
                facts.PaymentAmountPaise != facts.OrderAmountPaise ||
                facts.OrderAmountPaise != facts.CheckoutAmountPaise)
            {
                return "Payment amount does not match the order.";
            }

            if (!facts.CheckoutFound)
            {
                return "Order was not created for this booking.";
            }

            if (facts.IsEventBooking)
            {
                if (facts.CheckoutEventId <= 0 || facts.CheckoutEventId != facts.EventBookingEventId)
                {
                    return "Order does not belong to this event booking.";
                }

                if (facts.CheckoutUserId != facts.EventBookingUserId)
                {
                    return "Order does not belong to this customer.";
                }

                if (facts.NotesEventId > 0 && facts.NotesEventId != facts.EventBookingEventId)
                {
                    return "Order does not belong to this event booking.";
                }

                return null;
            }

            if (facts.CheckoutAppointmentId > 0 && facts.CheckoutAppointmentId != facts.AppointmentId)
            {
                return "Order was already used for a different appointment.";
            }

            if (facts.CheckoutUserId != facts.AppointmentUserId ||
                facts.CheckoutOrganisationId != facts.AppointmentOrganisationId ||
                (facts.CheckoutLocationId > 0 && facts.CheckoutLocationId != facts.AppointmentLocationId))
            {
                return "Order does not belong to this appointment.";
            }

            if (facts.NotesAppointmentId > 0 && facts.NotesAppointmentId != facts.AppointmentId)
            {
                return "Order does not belong to this appointment.";
            }

            if (facts.NotesUserId > 0 && facts.NotesUserId != facts.AppointmentUserId)
            {
                return "Order does not belong to this customer.";
            }

            if (facts.NotesLocationId > 0 && facts.NotesLocationId != facts.AppointmentLocationId)
            {
                return "Order does not belong to this location.";
            }

            return null;
        }
    }
}
