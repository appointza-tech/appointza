using appointza.Models;
using appointza.Utils;
using System.Data.Common;

namespace appointza.Services
{
    public class SupportTicketService
    {
        private readonly IDbProvider dbprovider;
        private bool _tableEnsured;

        public SupportTicketService(IDbProvider dbprovider)
        {
            this.dbprovider = dbprovider;
        }

        private async Task EnsureTable(IDb db)
        {
            if (_tableEnsured) return;

            const string ddl = @"
                CREATE TABLE IF NOT EXISTS support_tickets (
                    id BIGSERIAL PRIMARY KEY,
                    organisation_id BIGINT NOT NULL,
                    user_id BIGINT NOT NULL,
                    conversation_id UUID NULL,
                    module VARCHAR(100) NOT NULL,
                    what_tried TEXT NOT NULL,
                    details TEXT NOT NULL DEFAULT '',
                    screen_id VARCHAR(100),
                    current_url VARCHAR(500),
                    status VARCHAR(30) NOT NULL DEFAULT 'open',
                    resolved_at TIMESTAMPTZ NULL,
                    resolved_by BIGINT NULL,
                    resolver_notes TEXT NULL,
                    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                    CONSTRAINT support_tickets_status_chk CHECK (status IN ('open', 'resolved'))
                );
                CREATE INDEX IF NOT EXISTS idx_support_tickets_status_created
                    ON support_tickets (status, created_at DESC);
                CREATE INDEX IF NOT EXISTS idx_support_tickets_org
                    ON support_tickets (organisation_id, created_at DESC);
                CREATE INDEX IF NOT EXISTS idx_support_tickets_user
                    ON support_tickets (user_id, created_at DESC);
            ";

            using (var command = db.GetCommand(ddl))
            {
                await db.ExecuteNonQuery(command);
            }

            _tableEnsured = true;
        }

        private static string S(DbDataReader reader, string column)
        {
            try
            {
                return reader[column] == DBNull.Value ? "" : reader[column].ToString() ?? "";
            }
            catch
            {
                return "";
            }
        }

        private static long L(DbDataReader reader, string column)
        {
            return reader[column] == DBNull.Value ? 0 : Convert.ToInt64(reader[column]);
        }

        private SupportTicket Map(DbDataReader reader, bool includeJoins = false)
        {
            var ticket = new SupportTicket
            {
                id = L(reader, "id"),
                organisation_id = L(reader, "organisation_id"),
                user_id = L(reader, "user_id"),
                module = S(reader, "module"),
                what_tried = S(reader, "what_tried"),
                details = S(reader, "details"),
                screen_id = S(reader, "screen_id"),
                current_url = S(reader, "current_url"),
                status = string.IsNullOrEmpty(S(reader, "status")) ? "open" : S(reader, "status"),
                resolver_notes = S(reader, "resolver_notes"),
                created_at = reader["created_at"] == DBNull.Value ? Base.GetMinimumDate() : Convert.ToDateTime(reader["created_at"]),
                updated_at = reader["updated_at"] == DBNull.Value ? Base.GetMinimumDate() : Convert.ToDateTime(reader["updated_at"]),
            };

            if (reader["conversation_id"] != DBNull.Value && Guid.TryParse(reader["conversation_id"].ToString(), out var cid))
                ticket.conversation_id = cid;

            if (reader["resolved_at"] != DBNull.Value)
                ticket.resolved_at = Convert.ToDateTime(reader["resolved_at"]);

            if (reader["resolved_by"] != DBNull.Value)
                ticket.resolved_by = Convert.ToInt64(reader["resolved_by"]);

            if (includeJoins)
            {
                ticket.organisation_name = S(reader, "organisation_name");
                ticket.user_name = S(reader, "user_name");
                ticket.user_email = S(reader, "user_email");
                ticket.user_mobile = S(reader, "user_mobile");
            }

            return ticket;
        }

        public async Task<SupportTicket> Create(SupportTicketCreateReq req, long organisationId, long userId)
        {
            if (req == null) throw new ArgumentException("Ticket details are required.");
            if (string.IsNullOrWhiteSpace(req.module)) throw new ArgumentException("Module is required.");
            if (string.IsNullOrWhiteSpace(req.what_tried)) throw new ArgumentException("Please describe what you were trying to do.");
            if (organisationId <= 0 || userId <= 0) throw new UnauthorizedAccessException("Organisation context required.");

            Guid? conversationId = null;
            if (!string.IsNullOrWhiteSpace(req.conversation_id) && Guid.TryParse(req.conversation_id, out var parsed))
                conversationId = parsed;

            var ticket = new SupportTicket
            {
                organisation_id = organisationId,
                user_id = userId,
                conversation_id = conversationId,
                module = req.module.Trim(),
                what_tried = req.what_tried.Trim(),
                details = (req.details ?? "").Trim(),
                screen_id = (req.screen_id ?? "").Trim(),
                current_url = (req.current_url ?? "").Trim(),
                status = "open",
                created_at = DateTime.UtcNow,
                updated_at = DateTime.UtcNow,
            };

            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();
                await EnsureTable(db);
                const string query = @"
                    INSERT INTO support_tickets (
                        organisation_id, user_id, conversation_id, module, what_tried, details,
                        screen_id, current_url, status, created_at, updated_at
                    )
                    VALUES (
                        @organisation_id, @user_id, @conversation_id, @module, @what_tried, @details,
                        @screen_id, @current_url, @status, @created_at, @updated_at
                    )
                    RETURNING id;
                ";
                using (DbCommand command = db.GetCommand(query))
                {
                    db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = ticket.organisation_id;
                    db.AddParameter(command, "user_id", DbTypes.Types.Long).Value = ticket.user_id;
                    var convParam = db.AddParameter(command, "conversation_id", DbTypes.Types.Uuid);
                    convParam.Value = ticket.conversation_id.HasValue ? ticket.conversation_id.Value : (object)DBNull.Value;
                    db.AddParameter(command, "module", DbTypes.Types.String).Value = ticket.module;
                    db.AddParameter(command, "what_tried", DbTypes.Types.String).Value = ticket.what_tried;
                    db.AddParameter(command, "details", DbTypes.Types.String).Value = ticket.details;
                    db.AddParameter(command, "screen_id", DbTypes.Types.String).Value = ticket.screen_id;
                    db.AddParameter(command, "current_url", DbTypes.Types.String).Value = ticket.current_url;
                    db.AddParameter(command, "status", DbTypes.Types.String).Value = ticket.status;
                    db.AddParameter(command, "created_at", DbTypes.Types.DateTime).Value = ticket.created_at;
                    db.AddParameter(command, "updated_at", DbTypes.Types.DateTime).Value = ticket.updated_at;

                    using (DbDataReader reader = await db.Execute(command))
                    {
                        if (!await reader.ReadAsync())
                            throw new Exception("Failed to create support ticket.");
                        ticket.id = Convert.ToInt64(reader["id"]);
                    }
                }
            }

            return ticket;
        }

        public async Task<SupportTicketListRes> ListForSuperAdmin(SupportTicketSelectReq req)
        {
            req ??= new SupportTicketSelectReq();
            var page = req.page < 1 ? 1 : req.page;
            var size = req.page_size < 1 ? 20 : Math.Min(req.page_size, 100);
            var result = new SupportTicketListRes { page = page, page_size = size };

            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();
                await EnsureTable(db);

                var where = new List<string>();
                if (req.id > 0) where.Add("t.id = @id");
                if (!string.IsNullOrWhiteSpace(req.status)) where.Add("t.status = @status");
                if (req.organisation_id > 0) where.Add("t.organisation_id = @organisation_id");
                if (req.user_id > 0) where.Add("t.user_id = @user_id");
                var search = (req.search ?? "").Trim().ToLowerInvariant();
                if (search.Length > 0)
                {
                    where.Add(@"(LOWER(COALESCE(t.module, '')) LIKE @q
                                 OR LOWER(COALESCE(t.what_tried, '')) LIKE @q
                                 OR LOWER(COALESCE(t.details, '')) LIKE @q
                                 OR LOWER(COALESCE(o.name, '')) LIKE @q
                                 OR LOWER(COALESCE(u.name, '')) LIKE @q
                                 OR LOWER(COALESCE(u.email, '')) LIKE @q
                                 OR COALESCE(u.mobile, '') LIKE @q)");
                }
                var whereSql = where.Count > 0 ? "WHERE " + string.Join(" AND ", where) : "";

                void Bind(DbCommand c)
                {
                    if (req.id > 0) db.AddParameter(c, "id", DbTypes.Types.Long).Value = req.id;
                    if (!string.IsNullOrWhiteSpace(req.status))
                        db.AddParameter(c, "status", DbTypes.Types.String).Value = req.status.Trim();
                    if (req.organisation_id > 0)
                        db.AddParameter(c, "organisation_id", DbTypes.Types.Long).Value = req.organisation_id;
                    if (req.user_id > 0)
                        db.AddParameter(c, "user_id", DbTypes.Types.Long).Value = req.user_id;
                    if (search.Length > 0)
                        db.AddParameter(c, "q", DbTypes.Types.String).Value = "%" + search + "%";
                }

                var countCommand = db.GetCommand(@"
                    SELECT COUNT(*) AS total
                    FROM support_tickets t
                    LEFT JOIN Organisation o ON o.id = t.organisation_id
                    LEFT JOIN Users u ON u.id = t.user_id
                    " + whereSql);
                Bind(countCommand);
                using (DbDataReader reader = await db.Execute(countCommand))
                {
                    if (await reader.ReadAsync()) result.total = L(reader, "total");
                }

                var listCommand = db.GetCommand(@"
                    SELECT
                        t.id, t.organisation_id, t.user_id, t.conversation_id, t.module, t.what_tried, t.details,
                        t.screen_id, t.current_url, t.status, t.resolved_at, t.resolved_by, t.resolver_notes,
                        t.created_at, t.updated_at,
                        COALESCE(o.name, '') AS organisation_name,
                        COALESCE(u.name, '') AS user_name,
                        COALESCE(u.email, '') AS user_email,
                        COALESCE(u.mobile, '') AS user_mobile
                    FROM support_tickets t
                    LEFT JOIN Organisation o ON o.id = t.organisation_id
                    LEFT JOIN Users u ON u.id = t.user_id
                    " + whereSql + @"
                    ORDER BY t.created_at DESC, t.id DESC
                    LIMIT @pagesize OFFSET @pageoffset");
                Bind(listCommand);
                db.AddParameter(listCommand, "pagesize", DbTypes.Types.Integer).Value = size;
                db.AddParameter(listCommand, "pageoffset", DbTypes.Types.Integer).Value = (page - 1) * size;
                using (DbDataReader reader = await db.Execute(listCommand))
                {
                    while (await reader.ReadAsync())
                        result.items.Add(Map(reader, includeJoins: true));
                }
            }

            return result;
        }

        public async Task<SupportTicket?> Resolve(long id, long resolverUserId, string? notes)
        {
            if (id <= 0) throw new ArgumentException("Ticket id is required.");
            if (resolverUserId <= 0) throw new UnauthorizedAccessException("Unauthorized");

            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();
                await EnsureTable(db);
                const string query = @"
                    UPDATE support_tickets
                    SET
                        status = 'resolved',
                        resolved_at = @resolved_at,
                        resolved_by = @resolved_by,
                        resolver_notes = @resolver_notes,
                        updated_at = @updated_at
                    WHERE id = @id
                    RETURNING
                        id, organisation_id, user_id, conversation_id, module, what_tried, details,
                        screen_id, current_url, status, resolved_at, resolved_by, resolver_notes,
                        created_at, updated_at;
                ";
                using (DbCommand command = db.GetCommand(query))
                {
                    db.AddParameter(command, "id", DbTypes.Types.Long).Value = id;
                    db.AddParameter(command, "resolved_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                    db.AddParameter(command, "resolved_by", DbTypes.Types.Long).Value = resolverUserId;
                    db.AddParameter(command, "resolver_notes", DbTypes.Types.String).Value = (notes ?? "").Trim();
                    db.AddParameter(command, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;

                    using (DbDataReader reader = await db.Execute(command))
                    {
                        if (!await reader.ReadAsync()) return null;
                        return Map(reader);
                    }
                }
            }
        }
    }
}
