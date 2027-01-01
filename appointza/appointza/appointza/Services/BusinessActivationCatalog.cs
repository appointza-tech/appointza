using System.Data.Common;
using appointza.Utils;

namespace appointza.Services
{
    /// <summary>
    /// Business activation: an organisation counts as activated when it creates its first
    /// catalog item (service, event, or room). The check counts existing rows across all three
    /// tables BEFORE the insert, including soft-deleted rows, so existing businesses that add
    /// more items (or re-create deleted ones) are never flagged.
    /// </summary>
    public static class BusinessActivationCatalog
    {
        public const string CountSql = @"
            SELECT
                (SELECT COUNT(*) FROM organisationservices WHERE organisationid = @organisationid)
              + (SELECT COUNT(*) FROM events WHERE organisation_id = @organisationid)
              + (SELECT COUNT(*) FROM organisation_rooms WHERE organisation_id = @organisationid) AS total";

        /// <summary>Returns true only when the organisation has no services, events, or rooms yet. Never throws.</summary>
        public static async Task<bool> IsCatalogEmptyTransaction(IDb db, long organisationId)
        {
            if (organisationId <= 0) return false;
            try
            {
                // The rooms table is created lazily; make sure it exists before counting.
                await HospitalitySchemaBootstrap.EnsureSchemaTransaction(db);
                DbCommand command = db.GetCommand(CountSql);
                db.AddParameter(command, "organisationid", DbTypes.Types.Long).Value = organisationId;
                using (DbDataReader reader = await db.Execute(command))
                {
                    if (await reader.ReadAsync())
                    {
                        var total = reader["total"] == DBNull.Value ? 0L : Convert.ToInt64(reader["total"]);
                        return total == 0;
                    }
                }
                return false;
            }
            catch
            {
                // Analytics must never break a create.
                return false;
            }
        }
    }
}
