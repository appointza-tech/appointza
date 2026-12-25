namespace appointza.Utils
{
    /// <summary>
    /// Appointment dates are interpreted in India Standard Time (Asia/Kolkata).
    /// </summary>
    public static class IndiaClock
    {
        static readonly TimeZoneInfo Zone = ResolveZone();

        public static TimeZoneInfo ZoneInfo => Zone;

        public static DateTime Now(DateTime utcNow)
        {
            var utc = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
            return TimeZoneInfo.ConvertTimeFromUtc(utc, Zone);
        }

        public static DateTime Today(DateTime utcNow) => Now(utcNow).Date;

        /// <summary>
        /// Calendar day the customer picked. UTC midnight is the date the UI sends
        /// (local Y-M-D encoded as Date.UTC), not an instant to shift into the previous day.
        /// </summary>
        public static DateTime CalendarDate(DateTime value)
        {
            if (value.Kind == DateTimeKind.Utc && value.TimeOfDay == TimeSpan.Zero)
            {
                return DateTime.SpecifyKind(value.Date, DateTimeKind.Unspecified);
            }

            if (value.Kind == DateTimeKind.Utc)
            {
                return TimeZoneInfo.ConvertTimeFromUtc(value, Zone).Date;
            }

            return value.Date;
        }

        public static bool IsPastSlot(DateTime appointment, TimeSpan fromTime, DateTime utcNow)
        {
            var day = CalendarDate(appointment);
            var today = Today(utcNow);
            if (day.Date < today) return true;
            if (day.Date > today) return false;
            return fromTime <= Now(utcNow).TimeOfDay;
        }

        static TimeZoneInfo ResolveZone()
        {
            foreach (var id in new[] { "Asia/Kolkata", "India Standard Time" })
            {
                if (TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone))
                {
                    return zone;
                }
            }

            return TimeZoneInfo.Utc;
        }
    }
}
