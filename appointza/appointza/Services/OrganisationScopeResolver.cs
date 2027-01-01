using appointza.Models;
using appointza.Utils;

namespace appointza.Services
{
    /// <summary>
    /// Resolves the authenticated organisation for owners and staff.
    /// Staff JWTs keep organisationid = 0; the org is loaded from Staff / OrganisationLocation.
    /// </summary>
    public class OrganisationScopeResolver
    {
        private readonly TenantAccessService _tenantAccess;
        private readonly RequestState _requestState;

        public OrganisationScopeResolver(TenantAccessService tenantAccess, RequestState requestState)
        {
            _tenantAccess = tenantAccess;
            _requestState = requestState;
        }

        public static bool IsStaff(UsersContext? ctx) =>
            ctx != null && (ctx.isStaff || (ctx.organisationid <= 0 && ctx.organisationlocationid > 0));

        public async Task<long> ResolveAsync(long requested = 0, bool requireClientsPermission = false)
        {
            var ctx = _requestState.usercontext;
            if (ctx == null || CallerScope.ActorId(ctx) <= 0)
            {
                // Workers / webhooks may pass an explicit org when there is no user.
                return requested > 0 ? requested : 0;
            }

            if (IsStaff(ctx) && requireClientsPermission && ctx.userpermission?.editandviewClients != true)
            {
                throw new UnauthorizedAccessException("Staff permission editandviewClients is required.");
            }

            var scope = await _tenantAccess.GetAsync();
            var orgId = scope.OrganisationId;
            if (orgId <= 0)
            {
                throw new Exception("Organisation is required.");
            }

            if (requested > 0 && requested != orgId)
            {
                throw new UnauthorizedAccessException("Cross-organisation access is not allowed.");
            }

            return orgId;
        }

        public async Task EnrichStaffContextAsync(UsersContext ctx)
        {
            if (ctx == null || ctx.userid <= 0) return;
            if (ctx.organisationid <= 0 && ctx.organisationlocationid > 0)
            {
                ctx.isStaff = true;
                var scope = await _tenantAccess.GetAsync();
                if (scope.OrganisationId > 0)
                {
                    // Keep JWT organisationid semantics for the client; request context gets the resolved org
                    // only after isStaff is set so role checks can still distinguish staff from owners.
                    ctx.organisationid = scope.OrganisationId;
                }
            }
        }
    }
}
