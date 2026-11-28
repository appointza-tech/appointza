using System.Data.Common;
using appointza.Utils;

namespace appointza.Services
{
    internal static class HospitalityCustomerHelper
    {
        /// <summary>
        /// Finds an existing active Appointza user by last-10 mobile digits or inserts a pure customer record
        /// (organisationid = 0) without triggering any OTP.
        /// </summary>
        public static async Task<long> ResolveOrCreateCustomerUserIdTransaction(
            IDb db,
            string guestName,
            string phone,
            string? email,
            long locationId,
            long fallbackUserId = 0)
        {
            var digits = new string((phone ?? "").Where(char.IsDigit).ToArray());
            var tail = digits.Length >= 10 ? digits[^10..] : digits;
            if (!string.IsNullOrEmpty(tail))
            {
                const string findSql = @"
                    SELECT id FROM users
                    WHERE COALESCE(isactive, TRUE) = TRUE
                      AND RIGHT(REGEXP_REPLACE(COALESCE(mobile, ''), '\D', '', 'g'), 10) = @tail
                    ORDER BY id ASC
                    LIMIT 1";
                DbCommand findCmd = db.GetCommand(findSql);
                db.AddParameter(findCmd, "tail", DbTypes.Types.String).Value = tail;
                using DbDataReader reader = await db.Execute(findCmd);
                if (await reader.ReadAsync() && reader["id"] != DBNull.Value)
                    return Convert.ToInt64(reader["id"]);
            }

            if (fallbackUserId > 0)
                return fallbackUserId;

            const string insertSql = @"
                INSERT INTO users (name, email, mobile, mobilecountrycode, organisationid, locationid, isactive, createdon, modifiedon)
                VALUES (@name, @email, @mobile, '+91', 0, @locationid, TRUE, @now, @now)
                RETURNING id";
            DbCommand insertCmd = db.GetCommand(insertSql);
            var now = DateTime.UtcNow;
            db.AddParameter(insertCmd, "name", DbTypes.Types.String).Value = guestName;
            db.AddParameter(insertCmd, "email", DbTypes.Types.String).Value = (object?)email ?? DBNull.Value;
            db.AddParameter(insertCmd, "mobile", DbTypes.Types.String).Value = string.IsNullOrEmpty(tail) ? phone : tail;
            db.AddParameter(insertCmd, "locationid", DbTypes.Types.Long).Value = locationId > 0 ? locationId : DBNull.Value;
            db.AddParameter(insertCmd, "now", DbTypes.Types.DateTime).Value = now;
            using DbDataReader insertReader = await db.Execute(insertCmd);
            if (await insertReader.ReadAsync() && insertReader["id"] != DBNull.Value)
                return Convert.ToInt64(insertReader["id"]);
            return 0;
        }
    }
}
