using System.Data.Common;
using System.Globalization;
using System.Text.RegularExpressions;
using appointza.Utils;
using Npgsql;

namespace appointza.Services
{
    /// <summary>
    /// BUG-17: Shared BK-yyMMdd-XXXX generator with optional registry uniqueness.
    /// </summary>
    public static class BookingReferenceGenerator
    {
        public const int DefaultRetries = 10;
        public const int NarrowDigits = 4;
        public const int WideDigits = 6;

        static readonly Regex FormatRegex = new(
            @"^BK-\d{6}-\d{4,6}$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>Pure format helper for tests and callers.</summary>
        public static string Format(DateTime utcNow, int suffix, int digits = NarrowDigits)
        {
            if (digits < NarrowDigits) digits = NarrowDigits;
            if (digits > WideDigits) digits = WideDigits;
            var padded = Math.Abs(suffix).ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0');
            if (padded.Length > digits)
                padded = padded[^digits..];
            return $"BK-{utcNow:yyMMdd}-{padded}";
        }

        public static bool IsValidFormat(string? reference) =>
            !string.IsNullOrWhiteSpace(reference) && FormatRegex.IsMatch(reference.Trim());

        /// <summary>
        /// Builds a candidate code. Attempts 0..DefaultRetries-1 use 4-digit suffix (1000–9998);
        /// further attempts widen to 6 digits.
        /// </summary>
        public static string GenerateCandidate(int attempt, DateTime? utcNow = null, Random? random = null)
        {
            var now = utcNow ?? DateTime.UtcNow;
            var rng = random ?? Random.Shared;
            var digits = attempt >= DefaultRetries ? WideDigits : NarrowDigits;
            int suffix;
            if (digits == NarrowDigits)
            {
                // Match historical Next(1000, 9999) exclusive upper bound.
                suffix = rng.Next(1000, 9999);
            }
            else
            {
                suffix = rng.Next(0, 1_000_000);
            }
            return Format(now, suffix, digits);
        }

        /// <summary>
        /// Reserve a unique booking reference inside the caller's transaction.
        /// Uses hospitality_booking_references when present; otherwise falls back to scanning
        /// organisation_rooms JSON + status events (and logs a warning). Booking never fails
        /// solely because the migration is missing.
        /// </summary>
        public static async Task<string> ReserveUniqueReferenceTransaction(
            IDb db,
            string bookingGuid,
            long organisationId,
            long organisationLocationId,
            long organisationRoomId,
            ILogger? logger = null,
            DateTime? utcNow = null,
            Random? random = null)
        {
            var now = utcNow ?? DateTime.UtcNow;
            var rng = random ?? Random.Shared;
            var guid = string.IsNullOrWhiteSpace(bookingGuid) ? Guid.NewGuid().ToString("N") : bookingGuid.Trim();

            bool? registryAvailable = null;

            for (var attempt = 0; attempt < DefaultRetries + 20; attempt++)
            {
                var reference = GenerateCandidate(attempt, now, rng);

                if (registryAvailable != false)
                {
                    bool? inserted = null;
                    // SAVEPOINT so a missing registry table (or any registry error) does not abort
                    // the caller's booking transaction in PostgreSQL.
                    await ExecTransaction(db, "SAVEPOINT bug17_ref_registry");
                    try
                    {
                        inserted = await TryInsertRegistryTransaction(
                            db, reference, guid, organisationId, organisationLocationId, organisationRoomId);
                        await ExecTransaction(db, "RELEASE SAVEPOINT bug17_ref_registry");
                        registryAvailable = true;
                    }
                    catch (Exception ex)
                    {
                        await ExecTransaction(db, "ROLLBACK TO SAVEPOINT bug17_ref_registry");
                        await ExecTransaction(db, "RELEASE SAVEPOINT bug17_ref_registry");
                        registryAvailable = false;
                        logger?.LogWarning(
                            ex,
                            "BUG-17: hospitality_booking_references unavailable; falling back to in-transaction stay/event uniqueness check");
                    }

                    if (inserted == false)
                        continue; // already reserved by another booking

                    if (inserted == true)
                    {
                        // The registry starts empty, so also reject codes already used by existing stays/events.
                        if (await ReferenceExistsInStaysOrEventsTransaction(db, reference))
                        {
                            await DeleteRegistryTransaction(db, reference);
                            continue;
                        }
                        return reference;
                    }
                }

                if (await ReferenceExistsInStaysOrEventsTransaction(db, reference))
                    continue;

                return reference;
            }

            // Extremely unlikely; last resort with a 6-digit code that is not already used.
            for (var i = 0; i < 50; i++)
            {
                var last = Format(now, rng.Next(0, 1_000_000), WideDigits);
                if (!await ReferenceExistsInStaysOrEventsTransaction(db, last))
                {
                    logger?.LogWarning("BUG-17: exhausted booking reference retries; using {Reference}", last);
                    return last;
                }
            }
            var fallback = Format(now, rng.Next(0, 1_000_000), WideDigits);
            logger?.LogWarning("BUG-17: exhausted booking reference retries; using {Reference}", fallback);
            return fallback;
        }

        static async Task<bool> TryInsertRegistryTransaction(
            IDb db,
            string reference,
            string bookingGuid,
            long organisationId,
            long organisationLocationId,
            long organisationRoomId)
        {
            const string sql = @"
                INSERT INTO hospitality_booking_references (
                    reference, booking_guid, organisation_id, organisation_location_id, organisation_room_id
                )
                VALUES (
                    @reference, @booking_guid, @organisation_id, @organisation_location_id, @organisation_room_id
                )
                ON CONFLICT (reference) DO NOTHING";

            using DbCommand command = db.GetCommand(sql);
            db.AddParameter(command, "reference", DbTypes.Types.String).Value = reference;
            db.AddParameter(command, "booking_guid", DbTypes.Types.String).Value = bookingGuid;
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = organisationId;
            db.AddParameter(command, "organisation_location_id", DbTypes.Types.Long).Value = organisationLocationId;
            db.AddParameter(command, "organisation_room_id", DbTypes.Types.Long).Value = organisationRoomId;
            var rows = await db.ExecuteNonQuery(command);
            return rows > 0;
        }

        static async Task<bool> ReferenceExistsInStaysOrEventsTransaction(IDb db, string reference)
        {
            const string sql = @"
                SELECT 1
                WHERE EXISTS (
                    SELECT 1
                    FROM organisation_rooms r
                    WHERE COALESCE(r.booking->>'booking_id', '') = @reference
                       OR EXISTS (
                            SELECT 1
                            FROM jsonb_array_elements(
                                CASE
                                    WHEN jsonb_typeof(COALESCE(r.booking::jsonb->'stays', '[]'::jsonb)) = 'array'
                                        THEN r.booking::jsonb->'stays'
                                    ELSE '[]'::jsonb
                                END
                            ) s
                            WHERE COALESCE(s->>'booking_id', '') = @reference
                       )
                )
                OR EXISTS (
                    SELECT 1
                    FROM organisation_room_status_events e
                    WHERE e.booking_id = @reference
                )
                LIMIT 1";

            using DbCommand command = db.GetCommand(sql);
            db.AddParameter(command, "reference", DbTypes.Types.String).Value = reference;
            using DbDataReader reader = await db.Execute(command);
            return await reader.ReadAsync();
        }

        static async Task ExecTransaction(IDb db, string sql)
        {
            using DbCommand command = db.GetCommand(sql);
            await db.ExecuteNonQuery(command);
        }

        static async Task DeleteRegistryTransaction(IDb db, string reference)
        {
            using DbCommand command = db.GetCommand(
                "DELETE FROM hospitality_booking_references WHERE reference = @reference");
            db.AddParameter(command, "reference", DbTypes.Types.String).Value = reference;
            await db.ExecuteNonQuery(command);
        }
        static bool IsUndefinedTable(Exception ex)
        {
            for (Exception? e = ex; e != null; e = e.InnerException)
            {
                if (e is PostgresException pg && pg.SqlState == PostgresErrorCodes.UndefinedTable)
                    return true;
                if (e.Message.Contains("hospitality_booking_references", StringComparison.OrdinalIgnoreCase)
                    && e.Message.Contains("does not exist", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }
}
