using appointza.Models;

namespace appointza.Utils
{
    /// <summary>
    /// Who the current request is allowed to see. Organisation operators (owners and staff)
    /// are limited to one organisation. Customers are limited to their own user id.
    /// </summary>
    public sealed class CallerScope
    {
        public CallerScope(long userId, long organisationId)
        {
            UserId = userId;
            OrganisationId = organisationId;
        }

        public long UserId { get; }
        public long OrganisationId { get; }
        public bool IsAuthenticated => UserId > 0;
        public bool IsOrgOperator => IsAuthenticated && OrganisationId > 0;

        public bool Operates(long organisationId) =>
            IsOrgOperator && organisationId > 0 && OrganisationId == organisationId;

        public void RequireUser()
        {
            if (!IsAuthenticated)
            {
                throw new UnauthorizedAccessException("Unauthorized");
            }
        }

        public static long ActorId(UsersContext? user)
        {
            if (user == null) return 0;
            if (user.userid > 0) return user.userid;
            return user.id > 0 ? user.id : 0;
        }

        /// <summary>
        /// Appointment reads: operators see their organisation; everyone else sees only their rows.
        /// </summary>
        public void ApplyAppointmentRead(AppoinmentSelectReq req)
        {
            RequireUser();
            if (req == null) throw new UnauthorizedAccessException("Unauthorized");

            if (IsOrgOperator && (req.organisationid > 0 || req.userid <= 0 || req.userid != UserId))
            {
                req.organisationid = OrganisationId;
                return;
            }

            req.userid = UserId;
        }

        public void ApplyEventBookingRead(EventBookingSelectReq req)
        {
            RequireUser();
            if (req == null) throw new UnauthorizedAccessException("Unauthorized");

            if (IsOrgOperator && (req.organisation_id > 0 || req.user_id <= 0 || req.user_id != UserId))
            {
                req.organisation_id = (int)OrganisationId;
                return;
            }

            req.user_id = UserId;
        }

        public void RequireAppointmentAccess(long rowUserId, long rowOrganisationId)
        {
            RequireUser();
            if (rowUserId == UserId || Operates(rowOrganisationId))
            {
                return;
            }

            throw new UnauthorizedAccessException("Unauthorized");
        }

        public void RequireOrgOperator()
        {
            RequireUser();
            if (!IsOrgOperator)
            {
                throw new UnauthorizedAccessException("Unauthorized");
            }
        }

        /// <summary>
        /// CRM lead reads stay inside the caller's organisation. A foreign organisation_id is ignored.
        /// </summary>
        public void ApplyEnquiryRead(EnquirySelectReq req)
        {
            RequireOrgOperator();
            if (req == null) throw new UnauthorizedAccessException("Unauthorized");
            req.organisation_id = OrganisationId;
        }

        public void RequireEnquiryAccess(long rowOrganisationId)
        {
            RequireOrgOperator();
            if (!Operates(rowOrganisationId))
            {
                throw new UnauthorizedAccessException("Unauthorized");
            }
        }

        public long BookingUserId(long requestedUserId, long organisationId)
        {
            RequireUser();
            if (Operates(organisationId))
            {
                if (requestedUserId <= 0)
                {
                    throw new UnauthorizedAccessException("Unauthorized");
                }

                return requestedUserId;
            }

            return UserId;
        }
    }
}
