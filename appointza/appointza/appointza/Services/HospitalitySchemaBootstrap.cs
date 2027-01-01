using appointza.Utils;
using System.Data.Common;
using System.Text.RegularExpressions;
using Npgsql;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("appointza.Tests")]

namespace appointza.Services
{
    static class HospitalitySchemaBootstrap
    {
        private static volatile bool _schemaEnsured;
        private static bool _legacyEnsured;
        private static DateTimeOffset? _retryAt;
        private static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(3);
        private static readonly SemaphoreSlim _schemaLock = new(1, 1);
        private static int _savepointCounter;
        private static ILogger? _logger;
        internal static Func<DateTimeOffset> UtcNow = () => DateTimeOffset.UtcNow;
        internal static volatile bool NearbyUnavailable;

        internal static void ConfigureLogging(ILoggerFactory factory) =>
            _logger = factory.CreateLogger("appointza.Services.HospitalitySchemaBootstrap");

        static bool IsOptional(string sql) =>
            sql.Contains("organisation_location_nearby_place", StringComparison.OrdinalIgnoreCase);

        static bool IsNonFatalLegacyPrivilegeFailure(string sql, Exception ex)
        {
            if (FindPostgres(ex)?.SqlState != "42501")
                return false;
            var trimmed = sql.TrimStart();
            return trimmed.StartsWith("ALTER TABLE ", StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith("CREATE INDEX ", StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith("CREATE UNIQUE INDEX ", StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith("DROP INDEX ", StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith("UPDATE ", StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith("INSERT ", StringComparison.OrdinalIgnoreCase);
        }

        internal static PostgresException? FindPostgres(Exception ex)
        {
            for (Exception? e = ex; e != null; e = e.InnerException)
                if (e is PostgresException pg)
                    return pg;
            return null;
        }

        internal static void Log(string message, Exception? ex = null)
        {
            try
            {
                if (_logger != null)
                    _logger.LogError(ex, "{Message}", message);
                else
                    Console.Error.WriteLine(message);
            }
            catch
            {
                // Logging must not break the caller.
            }
        }

        internal static string Describe(Exception ex)
        {
            var pg = FindPostgres(ex);
            return pg != null
                ? $"SQLSTATE {pg.SqlState}: {pg.MessageText}" + (string.IsNullOrEmpty(pg.Detail) ? "" : $" Detail: {pg.Detail}")
                : $"{ex.GetType().Name}: {ex.Message}";
        }

        internal static async Task<string?> BeginSavepoint(IDb db)
        {
            bool active;
            using (var probe = db.GetCommand(""))
            {
                active = probe.Transaction != null;
                if (active && probe.Transaction is NpgsqlTransaction npgsql)
                    active = npgsql.Connection != null;
            }
            if (!active)
                return null;
            var name = "hospitality_sp_" + Interlocked.Increment(ref _savepointCounter);
            await db.ExecuteNonQuery(db.GetCommand("SAVEPOINT " + name));
            return name;
        }

        internal static async Task ReleaseSavepoint(IDb db, string? name)
        {
            if (name != null)
                await db.ExecuteNonQuery(db.GetCommand("RELEASE SAVEPOINT " + name));
        }

        internal static async Task RollbackSavepoint(IDb db, string? name)
        {
            if (name == null)
                return;
            await db.ExecuteNonQuery(db.GetCommand("ROLLBACK TO SAVEPOINT " + name));
            await ReleaseSavepoint(db, name);
        }

        public static async Task EnsureSchemaTransaction(IDb db)
        {
            if (_schemaEnsured)
                return;

            await _schemaLock.WaitAsync();
            try
            {
                if (_schemaEnsured)
                    return;
                if (_retryAt.HasValue && UtcNow() < _retryAt.Value)
                    return;

                string[] statements =
            [
                """
                CREATE TABLE IF NOT EXISTS organisation_hospitality_profile (
                    organisation_id       BIGINT PRIMARY KEY,
                    organisation_type     VARCHAR(30)  NOT NULL DEFAULT 'service',
                    property_type         VARCHAR(30)  NOT NULL DEFAULT 'hotel',
                    booking_type          VARCHAR(20)  NOT NULL DEFAULT 'overnight',
                    minimum_hours         INT          NOT NULL DEFAULT 2,
                    checkin_time          TIME         NOT NULL DEFAULT '14:00',
                    checkout_time         TIME         NOT NULL DEFAULT '11:00',
                    packages              JSONB        NOT NULL DEFAULT '[]'::jsonb,
                    food_menu             JSONB        NOT NULL DEFAULT '[]'::jsonb,
                    nearby_places         JSONB        NOT NULL DEFAULT '[]'::jsonb,
                    guest_services        JSONB        NOT NULL DEFAULT '[]'::jsonb,
                    created_at            TIMESTAMP    NOT NULL DEFAULT (NOW() AT TIME ZONE 'UTC'),
                    updated_at            TIMESTAMP    NOT NULL DEFAULT (NOW() AT TIME ZONE 'UTC')
                )
                """,
                """
                ALTER TABLE organisation_hospitality_profile
                    ADD COLUMN IF NOT EXISTS organisation_type VARCHAR(30) NOT NULL DEFAULT 'service'
                """,
                """
                ALTER TABLE organisation_hospitality_profile
                    ADD COLUMN IF NOT EXISTS property_type VARCHAR(30) NOT NULL DEFAULT 'hotel'
                """,
                """
                ALTER TABLE organisation_hospitality_profile
                    ADD COLUMN IF NOT EXISTS booking_type VARCHAR(20) NOT NULL DEFAULT 'overnight'
                """,
                """
                ALTER TABLE organisation_hospitality_profile
                    ADD COLUMN IF NOT EXISTS minimum_hours INT NOT NULL DEFAULT 2
                """,
                """
                ALTER TABLE organisation_hospitality_profile
                    ADD COLUMN IF NOT EXISTS checkin_time TIME NOT NULL DEFAULT '14:00'
                """,
                """
                ALTER TABLE organisation_hospitality_profile
                    ADD COLUMN IF NOT EXISTS checkout_time TIME NOT NULL DEFAULT '11:00'
                """,
                """
                ALTER TABLE organisation_hospitality_profile
                    ADD COLUMN IF NOT EXISTS packages JSONB NOT NULL DEFAULT '[]'::jsonb
                """,
                """
                ALTER TABLE organisation_hospitality_profile
                    ADD COLUMN IF NOT EXISTS food_menu JSONB NOT NULL DEFAULT '[]'::jsonb
                """,
                """
                ALTER TABLE organisation_hospitality_profile
                    ADD COLUMN IF NOT EXISTS nearby_places JSONB NOT NULL DEFAULT '[]'::jsonb
                """,
                """
                ALTER TABLE organisation_hospitality_profile
                    ADD COLUMN IF NOT EXISTS guest_services JSONB NOT NULL DEFAULT '[]'::jsonb
                """,
                """
                ALTER TABLE organisation_hospitality_profile
                    ADD COLUMN IF NOT EXISTS created_at TIMESTAMP NOT NULL DEFAULT (NOW() AT TIME ZONE 'UTC')
                """,
                """
                ALTER TABLE organisation_hospitality_profile
                    ADD COLUMN IF NOT EXISTS updated_at TIMESTAMP NOT NULL DEFAULT (NOW() AT TIME ZONE 'UTC')
                """,
                """
                ALTER TABLE organisation_hospitality_profile
                    ADD COLUMN IF NOT EXISTS cancellation_policy TEXT NOT NULL DEFAULT ''
                """,
                """
                ALTER TABLE organisation_hospitality_profile
                    ADD COLUMN IF NOT EXISTS payment_policy TEXT NOT NULL DEFAULT ''
                """,
                """
                ALTER TABLE organisation_hospitality_profile
                    ADD COLUMN IF NOT EXISTS overnight_time_mode VARCHAR(20) NOT NULL DEFAULT 'fixed'
                """,
                """
                CREATE INDEX IF NOT EXISTS idx_org_hospitality_profile_type
                    ON organisation_hospitality_profile (organisation_type)
                """,
                """
                CREATE TABLE IF NOT EXISTS organisation_rooms (
                    id                        BIGSERIAL PRIMARY KEY,
                    organisation_id           BIGINT       NOT NULL,
                    organisation_location_id  BIGINT,
                    room_number               VARCHAR(50)  NOT NULL,
                    room_name                 VARCHAR(255) NOT NULL DEFAULT '',
                    room_type                 VARCHAR(30)  NOT NULL DEFAULT 'double',
                    floor_number              INT          NOT NULL DEFAULT 1,
                    building_wing             VARCHAR(100) NOT NULL DEFAULT '',
                    status                    VARCHAR(30)  NOT NULL DEFAULT 'available',
                    capacity                  JSONB        NOT NULL DEFAULT '{}'::jsonb,
                    pricing                   JSONB        NOT NULL DEFAULT '{}'::jsonb,
                    amenities                 JSONB        NOT NULL DEFAULT '[]'::jsonb,
                    main_photo                TEXT         NOT NULL DEFAULT '',
                    gallery_photos            JSONB        NOT NULL DEFAULT '[]'::jsonb,
                    booking_rules             JSONB        NOT NULL DEFAULT '{}'::jsonb,
                    guest                     JSONB,
                    booking                   JSONB,
                    payment                   JSONB,
                    cleaning_assignment       JSONB,
                    isactive                  BOOLEAN      NOT NULL DEFAULT TRUE,
                    created_at                TIMESTAMP    NOT NULL DEFAULT (NOW() AT TIME ZONE 'UTC'),
                    updated_at                TIMESTAMP    NOT NULL DEFAULT (NOW() AT TIME ZONE 'UTC')
                )
                """,
                """
                CREATE INDEX IF NOT EXISTS idx_org_rooms_org
                    ON organisation_rooms (organisation_id)
                    WHERE isactive = TRUE
                """,
                """
                DROP INDEX IF EXISTS uq_org_rooms_number
                """,
                """
                CREATE UNIQUE INDEX IF NOT EXISTS uq_org_rooms_number_location
                    ON organisation_rooms (organisation_id, organisation_location_id, room_number)
                    WHERE isactive = TRUE AND organisation_location_id IS NOT NULL
                """,
                """
                CREATE INDEX IF NOT EXISTS idx_org_rooms_location
                    ON organisation_rooms (organisation_location_id)
                    WHERE isactive = TRUE
                """,
                // BUG-17: unique booking reference registry (also mirrored in migrations/booking_reference_registry.sql)
                """
                CREATE TABLE IF NOT EXISTS hospitality_booking_references (
                    reference                  TEXT         PRIMARY KEY,
                    booking_guid               TEXT         NOT NULL DEFAULT '',
                    organisation_id            BIGINT,
                    organisation_location_id   BIGINT,
                    organisation_room_id       BIGINT,
                    created_at                 TIMESTAMP    NOT NULL DEFAULT (NOW() AT TIME ZONE 'UTC')
                )
                """,
                """
                CREATE INDEX IF NOT EXISTS idx_hospitality_booking_refs_org
                    ON hospitality_booking_references (organisation_id, organisation_location_id)
                """,
                """
                CREATE TABLE IF NOT EXISTS organisation_room_status_events (
                    id                         BIGSERIAL PRIMARY KEY,
                    organisation_id            BIGINT       NOT NULL,
                    organisation_location_id   BIGINT,
                    organisation_room_id       BIGINT       NOT NULL,
                    booking_id                 VARCHAR(100) NOT NULL DEFAULT '',
                    from_status                VARCHAR(30)  NOT NULL DEFAULT '',
                    to_status                  VARCHAR(30)  NOT NULL,
                    event_type                 VARCHAR(30)  NOT NULL,
                    changed_by_user_id         BIGINT,
                    changed_by_name            VARCHAR(255) NOT NULL DEFAULT '',
                    source                     VARCHAR(40)  NOT NULL DEFAULT 'api',
                    notes                      TEXT         NOT NULL DEFAULT '',
                    occurred_at                TIMESTAMP    NOT NULL DEFAULT (NOW() AT TIME ZONE 'UTC'),
                    created_at                 TIMESTAMP    NOT NULL DEFAULT (NOW() AT TIME ZONE 'UTC')
                )
                """,
                """
                CREATE INDEX IF NOT EXISTS idx_room_status_events_room_time
                    ON organisation_room_status_events (organisation_room_id, occurred_at DESC)
                """,
                """
                CREATE INDEX IF NOT EXISTS idx_room_status_events_org_booking
                    ON organisation_room_status_events (organisation_id, booking_id)
                    WHERE booking_id <> ''
                """,
                """
                ALTER TABLE Organisation
                    ADD COLUMN IF NOT EXISTS organisation_type VARCHAR(30) NOT NULL DEFAULT 'service'
                """,
                """
                CREATE INDEX IF NOT EXISTS idx_organisation_rooms_org_loc_active
                    ON organisation_rooms (organisation_id, organisation_location_id, isactive)
                """,
                """
                CREATE INDEX IF NOT EXISTS idx_organisation_rooms_status
                    ON organisation_rooms (organisation_id, organisation_location_id, status)
                    WHERE isactive = TRUE
                """,
                """
                CREATE INDEX IF NOT EXISTS idx_organisation_rooms_org_loc_status_order
                    ON organisation_rooms (organisation_id, organisation_location_id, status, floor_number, room_number)
                    WHERE isactive = TRUE
                """,
                """
                CREATE INDEX IF NOT EXISTS idx_room_status_events_org_room_booking_time
                    ON organisation_room_status_events (
                        organisation_id, organisation_location_id, organisation_room_id, booking_id, occurred_at DESC
                    )
                    WHERE booking_id <> ''
                """,
                """
                CREATE INDEX IF NOT EXISTS idx_appoinment_loc_date
                    ON appoinment (organisationlocationid, appoinmentdate)
                """,
                """
                CREATE INDEX IF NOT EXISTS idx_appoinment_org_loc_active
                    ON appoinment (organisationid, organisationlocationid, isactive)
                """,
                """
                CREATE INDEX IF NOT EXISTS idx_appoinment_client_org_active_date
                    ON appoinment (userid, organisationid, isactive, appoinmentdate DESC)
                """,
                """
                CREATE INDEX IF NOT EXISTS idx_event_bookings_event_user_active
                    ON event_bookings (event_id, user_id, isactive)
                """,
                // Backfill audit fields before creating history events for older completed stays.
                """
                UPDATE organisation_rooms r
                SET booking = jsonb_set(
                    r.booking::jsonb,
                    '{stays}',
                    (
                        SELECT COALESCE(jsonb_agg(
                            CASE
                                WHEN LOWER(COALESCE(s->>'status', '')) = 'checked_out'
                                     OR (
                                         COALESCE((s->>'closed')::boolean, FALSE) = TRUE
                                         AND LOWER(COALESCE(s->>'status', '')) NOT IN ('cancelled', 'no_show')
                                     )
                                THEN s || jsonb_build_object(
                                    'checked_out_at',
                                    COALESCE(
                                        NULLIF(s->>'checked_out_at', ''),
                                        to_char(COALESCE(r.updated_at, NOW() AT TIME ZONE 'UTC'), 'YYYY-MM-DD"T"HH24:MI:SS"Z"')
                                    ),
                                    'checked_out_by',
                                    COALESCE(NULLIF(s->>'checked_out_by', ''), 'System')
                                )
                                ELSE s
                            END
                        ), '[]'::jsonb)
                        FROM jsonb_array_elements(r.booking::jsonb->'stays') AS s
                    )
                ),
                updated_at = NOW() AT TIME ZONE 'UTC'
                WHERE r.isactive = TRUE
                  AND jsonb_typeof(COALESCE(r.booking::jsonb->'stays', '[]'::jsonb)) = 'array'
                  AND EXISTS (
                      SELECT 1
                      FROM jsonb_array_elements(r.booking::jsonb->'stays') AS s
                      WHERE (
                          LOWER(COALESCE(s->>'status', '')) = 'checked_out'
                          OR (
                              COALESCE((s->>'closed')::boolean, FALSE) = TRUE
                              AND LOWER(COALESCE(s->>'status', '')) NOT IN ('cancelled', 'no_show')
                          )
                      )
                      AND (
                          COALESCE(s->>'checked_out_at', '') = ''
                          OR COALESCE(s->>'checked_out_by', '') = ''
                      )
                  )
                """,
                // Backfill check-in history for completed stays that only retained the audit timestamp.
                """
                INSERT INTO organisation_room_status_events (
                    organisation_id, organisation_location_id, organisation_room_id, booking_id,
                    from_status, to_status, event_type, changed_by_user_id, changed_by_name,
                    source, notes, occurred_at, created_at
                )
                SELECT
                    r.organisation_id,
                    r.organisation_location_id,
                    r.id,
                    stay->>'booking_id',
                    'reserved',
                    'occupied',
                    'checkin',
                    NULL,
                    COALESCE(NULLIF(stay->>'checked_in_by', ''), 'System'),
                    'migration',
                    'Checked in (backfilled from stay audit)',
                    COALESCE(
                        NULLIF(stay->>'checked_in_at', '')::timestamptz AT TIME ZONE 'UTC',
                        r.updated_at,
                        NOW() AT TIME ZONE 'UTC'
                    ),
                    NOW() AT TIME ZONE 'UTC'
                FROM organisation_rooms r
                CROSS JOIN LATERAL jsonb_array_elements(
                    CASE
                        WHEN jsonb_typeof(COALESCE(r.booking::jsonb->'stays', '[]'::jsonb)) = 'array'
                            THEN r.booking::jsonb->'stays'
                        ELSE '[]'::jsonb
                    END
                ) AS stay
                WHERE r.isactive = TRUE
                  AND COALESCE(stay->>'booking_id', '') <> ''
                  AND COALESCE(stay->>'checked_in_at', '') <> ''
                  AND NOT EXISTS (
                      SELECT 1
                      FROM organisation_room_status_events e
                      WHERE e.organisation_room_id = r.id
                        AND e.booking_id = stay->>'booking_id'
                        AND LOWER(e.event_type) = 'checkin'
                  )
                """,
                // Backfill checkout events for historical completed stays missing a checkout row.
                """
                INSERT INTO organisation_room_status_events (
                    organisation_id, organisation_location_id, organisation_room_id, booking_id,
                    from_status, to_status, event_type, changed_by_user_id, changed_by_name,
                    source, notes, occurred_at, created_at
                )
                SELECT
                    r.organisation_id,
                    r.organisation_location_id,
                    r.id,
                    stay->>'booking_id',
                    'occupied',
                    'checkout_pending',
                    'checkout',
                    NULL,
                    COALESCE(NULLIF(stay->>'checked_out_by', ''), 'System'),
                    'migration',
                    'Checked out (backfilled from completed stay)',
                    COALESCE(
                        NULLIF(stay->>'checked_out_at', '')::timestamptz AT TIME ZONE 'UTC',
                        r.updated_at,
                        NOW() AT TIME ZONE 'UTC'
                    ),
                    NOW() AT TIME ZONE 'UTC'
                FROM organisation_rooms r
                CROSS JOIN LATERAL jsonb_array_elements(
                    CASE
                        WHEN jsonb_typeof(COALESCE(r.booking::jsonb->'stays', '[]'::jsonb)) = 'array'
                            THEN r.booking::jsonb->'stays'
                        ELSE '[]'::jsonb
                    END
                ) AS stay
                WHERE r.isactive = TRUE
                  AND COALESCE(stay->>'booking_id', '') <> ''
                  AND (
                      LOWER(COALESCE(stay->>'status', '')) = 'checked_out'
                      OR (
                          COALESCE((stay->>'closed')::boolean, FALSE) = TRUE
                          AND LOWER(COALESCE(stay->>'status', '')) NOT IN ('cancelled', 'no_show')
                      )
                  )
                  AND NOT EXISTS (
                      SELECT 1
                      FROM organisation_room_status_events e
                      WHERE e.organisation_room_id = r.id
                        AND e.booking_id = stay->>'booking_id'
                        AND LOWER(e.event_type) = 'checkout'
                  )
                """,
                // Bug 5 migration: transition past un-checked-in stays (check_out < IST today) to no_show
                """
                UPDATE organisation_rooms r
                SET booking = jsonb_set(
                        r.booking::jsonb,
                        '{stays}',
                        (
                            SELECT COALESCE(jsonb_agg(
                                CASE
                                    WHEN COALESCE((s->>'closed')::boolean, FALSE) = FALSE
                                         AND LOWER(COALESCE(s->>'status', 'reserved')) IN ('', 'reserved', 'confirmed', 'modification_requested')
                                         AND COALESCE(s->>'checked_in_at', '') = ''
                                         AND COALESCE(s->>'check_out', '') ~ '^\d{4}-\d{2}-\d{2}'
                                         AND LEFT(s->>'check_out', 10)::date < (NOW() AT TIME ZONE 'Asia/Kolkata')::date
                                    THEN s || jsonb_build_object('status', 'no_show', 'closed', TRUE)
                                    ELSE s
                                END
                            ), '[]'::jsonb)
                            FROM jsonb_array_elements(r.booking::jsonb->'stays') AS s
                        )
                    ),
                    updated_at = NOW() AT TIME ZONE 'UTC'
                WHERE r.isactive = TRUE
                  AND jsonb_typeof(COALESCE(r.booking::jsonb->'stays', '[]'::jsonb)) = 'array'
                  AND EXISTS (
                      SELECT 1
                      FROM jsonb_array_elements(r.booking::jsonb->'stays') AS s
                      WHERE COALESCE((s->>'closed')::boolean, FALSE) = FALSE
                        AND LOWER(COALESCE(s->>'status', 'reserved')) IN ('', 'reserved', 'confirmed', 'modification_requested')
                        AND COALESCE(s->>'checked_in_at', '') = ''
                        AND COALESCE(s->>'check_out', '') ~ '^\d{4}-\d{2}-\d{2}'
                        AND LEFT(s->>'check_out', 10)::date < (NOW() AT TIME ZONE 'Asia/Kolkata')::date
                  )
                """,
                """
                CREATE TABLE IF NOT EXISTS organisation_location_nearby_place (
                    id                        BIGSERIAL PRIMARY KEY,
                    organisationid            BIGINT       NOT NULL,
                    organisationlocationid    BIGINT       NOT NULL,
                    name                      VARCHAR(200) NOT NULL,
                    category                  VARCHAR(40)  NOT NULL DEFAULT 'other',
                    distance_text             VARCHAR(80)  NOT NULL DEFAULT '',
                    distance_km               NUMERIC(8,2),
                    travel_time_text          VARCHAR(80),
                    note                      VARCHAR(500),
                    sort_order                INT          NOT NULL DEFAULT 0,
                    is_visible                BOOLEAN      NOT NULL DEFAULT TRUE,
                    isactive                  BOOLEAN      NOT NULL DEFAULT TRUE,
                    createdby                 BIGINT       NOT NULL DEFAULT 0,
                    createdon                 TIMESTAMP    NOT NULL DEFAULT (NOW() AT TIME ZONE 'UTC'),
                    modifiedby                BIGINT       NOT NULL DEFAULT 0,
                    modifiedon                TIMESTAMP    NOT NULL DEFAULT (NOW() AT TIME ZONE 'UTC')
                )
                """,
                """
                CREATE INDEX IF NOT EXISTS idx_org_loc_nearby_place_location
                    ON organisation_location_nearby_place (organisationid, organisationlocationid, sort_order)
                    WHERE isactive = TRUE
                """,
                """
                ALTER TABLE organisation_location_nearby_place
                    ADD COLUMN IF NOT EXISTS image_url TEXT NULL
                """,
            ];

                var optionalFailed = false;
                foreach (var sql in statements)
                {
                    var optional = IsOptional(sql);
                    if (!optional && _legacyEnsured)
                        continue;

                    string? savepoint = null;
                    try
                    {
                        if (optional && optionalFailed && sql.TrimStart().StartsWith("CREATE INDEX", StringComparison.OrdinalIgnoreCase))
                            continue;
                        savepoint = await BeginSavepoint(db);
                        DbCommand cmd = db.GetCommand(sql);
                        await db.ExecuteNonQuery(cmd);
                        await ReleaseSavepoint(db, savepoint);
                    }
                    catch (Exception ex)
                    {
                        var statement = Regex.Replace(sql, @"\s+", " ").Trim();
                        Log($"Hospitality schema bootstrap failed. SQL: {statement} | Error: {Describe(ex)}", ex);
                        try
                        {
                            await RollbackSavepoint(db, savepoint);
                        }
                        catch (Exception rollbackEx)
                        {
                            Log($"Hospitality schema bootstrap could not roll back its savepoint. Error: {Describe(rollbackEx)}", rollbackEx);
                            if (optional)
                            {
                                optionalFailed = true;
                                _retryAt = UtcNow() + RetryDelay;
                                NearbyUnavailable = true;
                            }
                            throw;
                        }

                        // Keep existing failures for the original hospitality schema,
                        // except 42501 ownership/privilege errors on idempotent ALTER/INDEX/backfill statements
                        // (e.g. tables created by postgres in pgAdmin while the app runs as another role).
                        if (!optional)
                        {
                            if (IsNonFatalLegacyPrivilegeFailure(sql, ex))
                                continue;
                            throw;
                        }

                        optionalFailed = true;
                    }
                }

                _legacyEnsured = true;
                if (optionalFailed)
                {
                    NearbyUnavailable = true;
                    _retryAt = UtcNow() + RetryDelay;
                }
                else
                {
                    NearbyUnavailable = false;
                    _retryAt = null;
                    _schemaEnsured = true;
                }
            }
            finally
            {
                _schemaLock.Release();
            }
        }
    }
}
