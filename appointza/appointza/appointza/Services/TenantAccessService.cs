using appointza.Utils;
using System.Data.Common;

namespace appointza.Services
{
    public class TenantAccessService
    {
        readonly IDbProvider _dbProvider;
        readonly RequestState _requestState;

        public TenantAccessService(IDbProvider dbProvider, RequestState requestState)
        {
            _dbProvider = dbProvider;
            _requestState = requestState;
        }

        public async Task<CallerScope> GetAsync()
        {
            var user = _requestState.usercontext;
            var userId = CallerScope.ActorId(user);
            var organisationId = user?.organisationid ?? 0;
            if (userId > 0 && organisationId <= 0)
            {
                organisationId = await ResolveStaffOrganisationAsync(userId, user?.organisationlocationid ?? 0);
            }

            return new CallerScope(userId, organisationId);
        }

        async Task<long> ResolveStaffOrganisationAsync(long userId, long locationId)
        {
            using var db = await _dbProvider.GetDb();
            await db.Connect();
            var fromStaff = await ScalarLongAsync(db,
                "SELECT organisationid FROM Staff WHERE userid = @userid AND COALESCE(isactive, true) = true ORDER BY id DESC LIMIT 1",
                ("userid", userId));
            if (fromStaff > 0) return fromStaff;
            if (locationId <= 0) return 0;
            return await ScalarLongAsync(db,
                "SELECT organisationid FROM OrganisationLocation WHERE id = @id LIMIT 1",
                ("id", locationId));
        }

        static async Task<long> ScalarLongAsync(IDb db, string sql, (string Name, long Value) parameter)
        {
            var command = db.GetCommand(sql);
            db.AddParameter(command, parameter.Name, DbTypes.Types.Long).Value = parameter.Value;
            using var reader = await db.Execute(command);
            if (await reader.ReadAsync() && !reader.IsDBNull(0))
            {
                return Convert.ToInt64(reader.GetValue(0));
            }

            return 0;
        }
    }
}
