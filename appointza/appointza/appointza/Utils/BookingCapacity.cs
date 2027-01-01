namespace appointza.Utils
{
    public static class BookingCapacity
    {
        public static int DayNumber(DateTime calendarDate)
        {
            return ((int)calendarDate.DayOfWeek + 6) % 7 + 1;
        }

        public static bool Exceeds(int overlapping, long counter) =>
            counter > 0 && overlapping >= counter;

        public static int CountOverlaps(
            IEnumerable<(TimeSpan From, TimeSpan To, bool Occupies)> existing,
            TimeSpan from,
            TimeSpan to)
        {
            var count = 0;
            foreach (var row in existing)
            {
                if (row.Occupies && from < row.To && to > row.From)
                {
                    count++;
                }
            }

            return count;
        }

        public static string LockToken(long locationId, DateTime calendarDate) =>
            $"appt:{locationId}:{calendarDate:yyyyMMdd}";
    }
}
