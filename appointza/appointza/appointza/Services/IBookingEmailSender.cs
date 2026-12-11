namespace appointza.Services
{
    /// <summary>
    /// Fire-and-forget booking/cancel emails. Failures are logged and never fail the booking.
    /// </summary>
    public interface IBookingEmailSender
    {
        void QueueAppointmentBooked(BookingEmailPayload payload);
        void QueueAppointmentCancelled(BookingEmailPayload payload);
        void QueueStayBooked(BookingEmailPayload payload, string? adminEmail = null);
        void QueueStayCancelled(BookingEmailPayload payload);
    }

    public class BookingEmailPayload
    {
        public long OrganisationId { get; set; }
        public string OrganisationName { get; set; } = "";
        public string ToEmail { get; set; } = "";
        public string GuestName { get; set; } = "";
        public string Reference { get; set; } = "";
        public string DatesSummary { get; set; } = "";
        public decimal Amount { get; set; }
        public string LocationName { get; set; } = "";
    }
}
