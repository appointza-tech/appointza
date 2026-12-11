using System.Data.Common;
using appointza.Models;
using appointza.Utils;

namespace appointza.Services
{
    /// <summary>
    /// BUG-51 / BUG-52: link booked customers (users) to CRM enquiries (enquiries) by phone or email.
    /// Degrades when <c>enquiries.user_id</c> is not migrated yet.
    /// </summary>
    public class BookingCrmEnquiryLinkService
    {
        public const string LeadSourceBooking = "booking";
        public const string LeadStatusBooked = "booked";

        private readonly EnquiryService _enquiryService;
        private readonly ILogger<BookingCrmEnquiryLinkService> _logger;
        private readonly IDbProvider _dbProvider;

        public BookingCrmEnquiryLinkService(
            EnquiryService enquiryService,
            IDbProvider dbProvider,
            ILogger<BookingCrmEnquiryLinkService> logger)
        {
            _enquiryService = enquiryService;
            _dbProvider = dbProvider;
            _logger = logger;
        }

        /// <summary>
        /// Call inside an open booking transaction after the customer user id is known.
        /// Never throws — booking must succeed even when CRM link fails.
        /// </summary>
        public async Task LinkAfterBookingTransaction(
            IDb db,
            long organisationId,
            long customerUserId,
            string? displayName,
            string? phone,
            string? email,
            string source = LeadSourceBooking)
        {
            if (organisationId <= 0 || customerUserId <= 0)
            {
                return;
            }

            try
            {
                var user = await LoadUserSnapshotTransaction(db, customerUserId);
                var name = (displayName ?? user.name ?? "").Trim();
                var mobile = (phone ?? user.mobile ?? "").Trim();
                var mail = (email ?? user.email ?? "").Trim();

                var variants = WhatsAppInboundContactRules.PhoneLookupVariants(
                    WhatsAppInboundContactRules.NormalizePhoneDigits(mobile));
                var enquiryId = await FindEnquiryIdTransaction(db, organisationId, customerUserId, variants, mail);

                if (enquiryId <= 0)
                {
                    enquiryId = await InsertBookingLeadTransaction(
                        db,
                        organisationId,
                        customerUserId,
                        name,
                        mobile,
                        mail,
                        source);
                }
                else
                {
                    await PatchExistingLeadAfterBookingTransaction(
                        db,
                        organisationId,
                        enquiryId,
                        customerUserId,
                        name,
                        mobile,
                        mail);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "CRM enquiry link skipped for org {OrganisationId} user {UserId}",
                    organisationId,
                    customerUserId);
            }
        }

        /// <summary>
        /// Best-effort read-path sync so appointment customers appear in CRM leads list (capped).
        /// </summary>
        public async Task EnsureAppointmentCustomersAsLeadsAsync(long organisationId)
        {
            if (organisationId <= 0)
            {
                return;
            }

            try
            {
                using IDb db = await _dbProvider.GetDb();
                await db.Connect();
                await EnsureAppointmentCustomersAsLeadsTransaction(db, organisationId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "CRM read-sync skipped for org {OrganisationId}", organisationId);
            }
        }

        public async Task EnrichWithCustomerBookingInfoAsync(long organisationId, List<Enquiry> leads)
        {
            if (organisationId <= 0 || leads == null || leads.Count == 0)
            {
                return;
            }

            try
            {
                using IDb db = await _dbProvider.GetDb();
                await db.Connect();
                await EnrichWithCustomerBookingInfoTransaction(db, organisationId, leads);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "CRM booking enrichment skipped for org {OrganisationId}", organisationId);
            }
        }

        /// <summary>Link enquiry to an already-known customer user (e.g. inbound WhatsApp).</summary>
        public async Task TryLinkExistingEnquiryToUserTransaction(
            IDb db,
            long organisationId,
            long enquiryId,
            long customerUserId)
        {
            if (organisationId <= 0 || enquiryId <= 0 || customerUserId <= 0)
            {
                return;
            }

            try
            {
                if (await EnquirySchemaFlags.HasUserIdColumnAsync(db))
                {
                    using var cmd = db.GetCommand(@"
                        UPDATE enquiries
                        SET user_id = @user_id,
                            updated_at = @updated_at
                        WHERE id = @id
                          AND organisation_id = @organisation_id
                          AND (user_id IS NULL OR user_id = 0 OR user_id = @user_id);");
                    db.AddParameter(cmd, "user_id", DbTypes.Types.Long).Value = customerUserId;
                    db.AddParameter(cmd, "id", DbTypes.Types.Long).Value = enquiryId;
                    db.AddParameter(cmd, "organisation_id", DbTypes.Types.Long).Value = organisationId;
                    db.AddParameter(cmd, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                    await db.ExecuteNonQuery(cmd);
                }

                await AdvanceToBookedIfEligibleTransaction(db, organisationId, enquiryId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "CRM user link skipped for enquiry {EnquiryId} org {OrganisationId}",
                    enquiryId,
                    organisationId);
            }
        }

        private async Task EnsureAppointmentCustomersAsLeadsTransaction(IDb db, long organisationId)
        {
            const string sql = @"
                SELECT DISTINCT u.id,
                       COALESCE(NULLIF(BTRIM(u.name), ''), 'Customer') AS name,
                       COALESCE(u.email, '') AS email,
                       COALESCE(u.mobile, '') AS mobile
                FROM users u
                INNER JOIN appoinment a ON a.userid = u.id AND a.organisationid = @organisation_id
                WHERE COALESCE(a.isactive, TRUE) = TRUE
                  AND COALESCE(u.mobile, '') <> ''
                ORDER BY u.id DESC
                LIMIT 40;";

            using var command = db.GetCommand(sql);
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = organisationId;
            using var reader = await db.Execute(command);
            while (await reader.ReadAsync())
            {
                var userId = Convert.ToInt64(reader["id"]);
                var name = reader["name"]?.ToString() ?? "";
                var email = reader["email"]?.ToString() ?? "";
                var mobile = reader["mobile"]?.ToString() ?? "";
                await LinkAfterBookingTransaction(db, organisationId, userId, name, mobile, email, LeadSourceBooking);
            }
        }

        private async Task EnrichWithCustomerBookingInfoTransaction(IDb db, long organisationId, List<Enquiry> leads)
        {
            const string sql = @"
                SELECT a.userid AS user_id,
                       COUNT(*)::int AS booking_count,
                       MAX(a.appoinmentdate) AS last_booking_at
                FROM appoinment a
                WHERE a.organisationid = @organisation_id
                  AND COALESCE(a.isactive, TRUE) = TRUE
                GROUP BY a.userid;";

            var statsByUser = new Dictionary<long, (int count, DateTime? lastAt)>();
            using (var command = db.GetCommand(sql))
            {
                db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = organisationId;
                using var reader = await db.Execute(command);
                while (await reader.ReadAsync())
                {
                    if (reader["user_id"] == DBNull.Value) continue;
                    var uid = Convert.ToInt64(reader["user_id"]);
                    var count = reader["booking_count"] == DBNull.Value ? 0 : Convert.ToInt32(reader["booking_count"]);
                    DateTime? last = reader["last_booking_at"] == DBNull.Value
                        ? null
                        : Convert.ToDateTime(reader["last_booking_at"]);
                    statsByUser[uid] = (count, last);
                }
            }

            if (statsByUser.Count == 0)
            {
                return;
            }

            var phoneToUserId = new Dictionary<string, long>(StringComparer.Ordinal);
            var idList = string.Join(",", statsByUser.Keys);
            if (!string.IsNullOrEmpty(idList))
            {
                var usersSql = $@"
                SELECT id, COALESCE(mobile, '') AS mobile
                FROM users
                WHERE id IN ({idList});";
                using var userCmd = db.GetCommand(usersSql);
                using var userReader = await db.Execute(userCmd);
                while (await userReader.ReadAsync())
                {
                    var uid = Convert.ToInt64(userReader["id"]);
                    var mobile = userReader["mobile"]?.ToString() ?? "";
                    foreach (var variant in WhatsAppInboundContactRules.PhoneLookupVariants(
                                 WhatsAppInboundContactRules.NormalizePhoneDigits(mobile)))
                    {
                        phoneToUserId.TryAdd(variant, uid);
                    }
                }
            }

            foreach (var lead in leads)
            {
                long? uid = lead.user_id > 0 ? lead.user_id : null;
                if (!uid.HasValue && !string.IsNullOrWhiteSpace(lead.mobile))
                {
                    foreach (var variant in WhatsAppInboundContactRules.PhoneLookupVariants(
                                 WhatsAppInboundContactRules.NormalizePhoneDigits(lead.mobile)))
                    {
                        if (phoneToUserId.TryGetValue(variant, out var matched))
                        {
                            uid = matched;
                            break;
                        }
                    }
                }

                if (!uid.HasValue || !statsByUser.TryGetValue(uid.Value, out var stats))
                {
                    continue;
                }

                lead.customer_appointment_count = stats.count;
                lead.customer_last_booking_at = stats.lastAt;
                if (lead.user_id <= 0)
                {
                    lead.user_id = uid.Value;
                }
            }
        }

        private async Task<long> FindEnquiryIdTransaction(
            IDb db,
            long organisationId,
            long customerUserId,
            IReadOnlyList<string> phoneVariants,
            string email)
        {
            if (await EnquirySchemaFlags.HasUserIdColumnAsync(db))
            {
                using var byUser = db.GetCommand(@"
                    SELECT id FROM enquiries
                    WHERE organisation_id = @organisation_id
                      AND user_id = @user_id
                      AND (is_active IS NULL OR is_active = TRUE)
                    ORDER BY id ASC
                    LIMIT 1;");
                db.AddParameter(byUser, "organisation_id", DbTypes.Types.Long).Value = organisationId;
                db.AddParameter(byUser, "user_id", DbTypes.Types.Long).Value = customerUserId;
                using var userReader = await db.Execute(byUser);
                if (await userReader.ReadAsync())
                {
                    return Convert.ToInt64(userReader["id"]);
                }
            }

            foreach (var digits in phoneVariants)
            {
                using var byPhone = db.GetCommand(@"
                    SELECT id FROM enquiries
                    WHERE organisation_id = @organisation_id
                      AND (is_active IS NULL OR is_active = TRUE)
                      AND regexp_replace(COALESCE(mobile, ''), '[^0-9]', '', 'g') = @digits
                    ORDER BY id ASC
                    LIMIT 1;");
                db.AddParameter(byPhone, "organisation_id", DbTypes.Types.Long).Value = organisationId;
                db.AddParameter(byPhone, "digits", DbTypes.Types.String).Value = digits;
                using var phoneReader = await db.Execute(byPhone);
                if (await phoneReader.ReadAsync())
                {
                    return Convert.ToInt64(phoneReader["id"]);
                }
            }

            var normalizedEmail = NormalizeEmail(email);
            if (!string.IsNullOrEmpty(normalizedEmail))
            {
                using var byEmail = db.GetCommand(@"
                    SELECT id FROM enquiries
                    WHERE organisation_id = @organisation_id
                      AND (is_active IS NULL OR is_active = TRUE)
                      AND LOWER(BTRIM(COALESCE(email, ''))) = @email
                    ORDER BY id ASC
                    LIMIT 1;");
                db.AddParameter(byEmail, "organisation_id", DbTypes.Types.Long).Value = organisationId;
                db.AddParameter(byEmail, "email", DbTypes.Types.String).Value = normalizedEmail;
                using var emailReader = await db.Execute(byEmail);
                if (await emailReader.ReadAsync())
                {
                    return Convert.ToInt64(emailReader["id"]);
                }
            }

            return 0;
        }

        private async Task<long> InsertBookingLeadTransaction(
            IDb db,
            long organisationId,
            long customerUserId,
            string name,
            string mobile,
            string email,
            string source)
        {
            var digits = WhatsAppInboundContactRules.NormalizePhoneDigits(mobile);
            var enquiry = new Enquiry
            {
                name = string.IsNullOrWhiteSpace(name) ? "Customer" : name.Trim(),
                email = string.IsNullOrWhiteSpace(email) ? "" : email.Trim(),
                mobile = FormatMobileForStorage(digits, mobile),
                message = "",
                organisation_id = organisationId,
                status = LeadStatusBooked,
                source = source,
                is_active = true,
                lead_type = "customer",
                notes = "Auto-created when customer booked",
            };

            await _enquiryService.InsertTransaction(db, enquiry);
            if (enquiry.id > 0)
            {
                await SetUserIdIfSupportedTransaction(db, organisationId, enquiry.id, customerUserId);
            }

            return enquiry.id;
        }

        private async Task PatchExistingLeadAfterBookingTransaction(
            IDb db,
            long organisationId,
            long enquiryId,
            long customerUserId,
            string name,
            string mobile,
            string email)
        {
            await SetUserIdIfSupportedTransaction(db, organisationId, enquiryId, customerUserId);
            await AdvanceToBookedIfEligibleTransaction(db, organisationId, enquiryId);

            using var cmd = db.GetCommand(@"
                UPDATE enquiries
                SET name = CASE WHEN COALESCE(BTRIM(name), '') = '' AND @name <> '' THEN @name ELSE name END,
                    email = CASE WHEN COALESCE(BTRIM(email), '') = '' AND @email <> '' THEN @email ELSE email END,
                    mobile = CASE WHEN COALESCE(BTRIM(mobile), '') = '' AND @mobile <> '' THEN @mobile ELSE mobile END,
                    updated_at = @updated_at
                WHERE id = @id AND organisation_id = @organisation_id;");
            db.AddParameter(cmd, "id", DbTypes.Types.Long).Value = enquiryId;
            db.AddParameter(cmd, "organisation_id", DbTypes.Types.Long).Value = organisationId;
            db.AddParameter(cmd, "name", DbTypes.Types.String).Value = name;
            db.AddParameter(cmd, "email", DbTypes.Types.String).Value = string.IsNullOrWhiteSpace(email) ? "" : email.Trim();
            db.AddParameter(cmd, "mobile", DbTypes.Types.String).Value = FormatMobileForStorage(
                WhatsAppInboundContactRules.NormalizePhoneDigits(mobile),
                mobile);
            db.AddParameter(cmd, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            await db.ExecuteNonQuery(cmd);
        }

        private static async Task SetUserIdIfSupportedTransaction(
            IDb db,
            long organisationId,
            long enquiryId,
            long customerUserId)
        {
            if (!await EnquirySchemaFlags.HasUserIdColumnAsync(db))
            {
                return;
            }

            using var command = db.GetCommand(@"
                UPDATE enquiries
                SET user_id = @user_id,
                    updated_at = @updated_at
                WHERE id = @id
                  AND organisation_id = @organisation_id
                  AND (user_id IS NULL OR user_id = 0 OR user_id = @user_id);");
            db.AddParameter(command, "user_id", DbTypes.Types.Long).Value = customerUserId;
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = enquiryId;
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = organisationId;
            db.AddParameter(command, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            await db.ExecuteNonQuery(command);
        }

        private static async Task AdvanceToBookedIfEligibleTransaction(IDb db, long organisationId, long enquiryId)
        {
            using var command = db.GetCommand(@"
                UPDATE enquiries
                SET status = @booked,
                    updated_at = @updated_at
                WHERE id = @id
                  AND organisation_id = @organisation_id
                  AND (
                    LOWER(COALESCE(status, 'new')) IN ('new', '', 'contacted', 'in_progress')
                    OR LOWER(COALESCE(status, '')) = 'booked'
                  )
                  AND LOWER(COALESCE(status, '')) NOT IN ('converted', 'closed', 'lost', 'won');");
            db.AddParameter(command, "booked", DbTypes.Types.String).Value = LeadStatusBooked;
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = enquiryId;
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = organisationId;
            db.AddParameter(command, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            await db.ExecuteNonQuery(command);
        }

        private static async Task<(string name, string email, string mobile)> LoadUserSnapshotTransaction(IDb db, long userId)
        {
            using var command = db.GetCommand(@"
                SELECT COALESCE(name, '') AS name,
                       COALESCE(email, '') AS email,
                       COALESCE(mobile, '') AS mobile
                FROM users WHERE id = @id LIMIT 1;");
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = userId;
            using var reader = await db.Execute(command);
            if (!await reader.ReadAsync())
            {
                return ("", "", "");
            }

            return (
                reader["name"]?.ToString() ?? "",
                reader["email"]?.ToString() ?? "",
                reader["mobile"]?.ToString() ?? "");
        }

        private static string NormalizeEmail(string? email) =>
            string.IsNullOrWhiteSpace(email) ? "" : email.Trim().ToLowerInvariant();

        private static string FormatMobileForStorage(string digits, string rawMobile)
        {
            if (!string.IsNullOrWhiteSpace(digits))
            {
                return digits.StartsWith("91", StringComparison.Ordinal) && digits.Length == 12
                    ? $"+{digits}"
                    : digits;
            }

            return (rawMobile ?? "").Trim();
        }
    }

    internal static class EnquirySchemaFlags
    {
        private static bool? _hasUserIdColumn;

        public static async Task<bool> HasUserIdColumnAsync(IDb db)
        {
            if (_hasUserIdColumn.HasValue)
            {
                return _hasUserIdColumn.Value;
            }

            const string sql = @"
                SELECT 1
                FROM information_schema.columns
                WHERE table_schema = 'public'
                  AND table_name = 'enquiries'
                  AND column_name = 'user_id'
                LIMIT 1;";

            using var command = db.GetCommand(sql);
            using var reader = await db.Execute(command);
            _hasUserIdColumn = await reader.ReadAsync();
            return _hasUserIdColumn.Value;
        }

        public static void ResetCacheForTests() => _hasUserIdColumn = null;
    }
}