-- BUG-17: Read-only audit for missing / duplicate hospitality booking references.
-- SELECT / WITH only — safe to run as an owner audit. No INSERT/UPDATE/DELETE/DDL.
-- Targets of interest: BK-261118-1981, BK-261118-3709
-- Date: 2026-12-11

-- (a) List the two known references wherever they appear (stays JSON, legacy header, status events)
WITH targets AS (
    SELECT unnest(ARRAY['BK-261118-1981', 'BK-261118-3709']) AS reference
),
stay_hits AS (
    SELECT
        'stay_json'::text AS source,
        t.reference,
        r.organisation_id,
        r.organisation_location_id,
        r.id AS organisation_room_id,
        r.room_number,
        r.room_name,
        COALESCE(s->>'status', r.status) AS status,
        s->>'check_in' AS check_in,
        s->>'check_out' AS check_out,
        COALESCE(s->'guest'->>'name', r.guest->>'name') AS guest_name
    FROM targets t
    JOIN organisation_rooms r ON TRUE
    CROSS JOIN LATERAL jsonb_array_elements(
        CASE
            WHEN jsonb_typeof(COALESCE(r.booking::jsonb->'stays', '[]'::jsonb)) = 'array'
                THEN r.booking::jsonb->'stays'
            ELSE '[]'::jsonb
        END
    ) s
    WHERE COALESCE(s->>'booking_id', '') = t.reference
),
legacy_hits AS (
    SELECT
        'legacy_header'::text AS source,
        t.reference,
        r.organisation_id,
        r.organisation_location_id,
        r.id AS organisation_room_id,
        r.room_number,
        r.room_name,
        r.status,
        r.booking->>'check_in' AS check_in,
        r.booking->>'check_out' AS check_out,
        r.guest->>'name' AS guest_name
    FROM targets t
    JOIN organisation_rooms r
      ON COALESCE(r.booking->>'booking_id', '') = t.reference
),
event_hits AS (
    SELECT
        'status_event'::text AS source,
        t.reference,
        e.organisation_id,
        e.organisation_location_id,
        e.organisation_room_id,
        r.room_number,
        r.room_name,
        e.to_status AS status,
        NULL::text AS check_in,
        NULL::text AS check_out,
        NULL::text AS guest_name
    FROM targets t
    JOIN organisation_room_status_events e
      ON e.booking_id = t.reference
    LEFT JOIN organisation_rooms r ON r.id = e.organisation_room_id
)
SELECT * FROM stay_hits
UNION ALL
SELECT * FROM legacy_hits
UNION ALL
SELECT * FROM event_hits
ORDER BY reference, source, organisation_id, organisation_room_id;

-- (b) Stays with a missing/blank reference
SELECT
    r.organisation_id,
    r.organisation_location_id,
    r.id AS organisation_room_id,
    r.room_number,
    r.room_name,
    COALESCE(s->>'status', '') AS status,
    s->>'check_in' AS check_in,
    s->>'check_out' AS check_out,
    COALESCE(s->'guest'->>'name', '') AS guest_name,
    COALESCE(s->>'booking_guid', '') AS booking_guid
FROM organisation_rooms r
CROSS JOIN LATERAL jsonb_array_elements(
    CASE
        WHEN jsonb_typeof(COALESCE(r.booking::jsonb->'stays', '[]'::jsonb)) = 'array'
            THEN r.booking::jsonb->'stays'
        ELSE '[]'::jsonb
    END
) s
WHERE COALESCE(s->>'booking_id', '') = ''
ORDER BY r.organisation_id, r.id;

-- (c) Duplicate references across rooms/orgs (stays + legacy header)
WITH refs AS (
    SELECT
        COALESCE(s->>'booking_id', '') AS reference,
        r.organisation_id,
        r.organisation_location_id,
        r.id AS organisation_room_id,
        'stay'::text AS kind
    FROM organisation_rooms r
    CROSS JOIN LATERAL jsonb_array_elements(
        CASE
            WHEN jsonb_typeof(COALESCE(r.booking::jsonb->'stays', '[]'::jsonb)) = 'array'
                THEN r.booking::jsonb->'stays'
            ELSE '[]'::jsonb
        END
    ) s
    WHERE COALESCE(s->>'booking_id', '') <> ''

    UNION ALL

    SELECT
        COALESCE(r.booking->>'booking_id', '') AS reference,
        r.organisation_id,
        r.organisation_location_id,
        r.id AS organisation_room_id,
        'legacy'::text AS kind
    FROM organisation_rooms r
    WHERE COALESCE(r.booking->>'booking_id', '') <> ''
      AND (
            jsonb_typeof(COALESCE(r.booking::jsonb->'stays', '[]'::jsonb)) <> 'array'
            OR jsonb_array_length(COALESCE(r.booking::jsonb->'stays', '[]'::jsonb)) = 0
          )
)
SELECT
    reference,
    COUNT(*) AS occurrence_count,
    COUNT(DISTINCT organisation_id) AS organisation_count,
    COUNT(DISTINCT organisation_room_id) AS room_count,
    array_agg(DISTINCT organisation_id ORDER BY organisation_id) AS organisation_ids,
    array_agg(DISTINCT organisation_room_id ORDER BY organisation_room_id) AS room_ids
FROM refs
GROUP BY reference
HAVING COUNT(*) > 1
ORDER BY occurrence_count DESC, reference;

-- (d) References in status events but absent from room stays JSON (possible lost bookings)
WITH event_refs AS (
    SELECT DISTINCT
        e.booking_id AS reference,
        e.organisation_id,
        e.organisation_location_id,
        e.organisation_room_id
    FROM organisation_room_status_events e
    WHERE COALESCE(e.booking_id, '') <> ''
),
stay_refs AS (
    SELECT DISTINCT COALESCE(s->>'booking_id', '') AS reference
    FROM organisation_rooms r
    CROSS JOIN LATERAL jsonb_array_elements(
        CASE
            WHEN jsonb_typeof(COALESCE(r.booking::jsonb->'stays', '[]'::jsonb)) = 'array'
                THEN r.booking::jsonb->'stays'
            ELSE '[]'::jsonb
        END
    ) s
    WHERE COALESCE(s->>'booking_id', '') <> ''

    UNION

    SELECT DISTINCT COALESCE(r.booking->>'booking_id', '') AS reference
    FROM organisation_rooms r
    WHERE COALESCE(r.booking->>'booking_id', '') <> ''
)
SELECT
    er.reference,
    er.organisation_id,
    o.name AS organisation_name,
    er.organisation_location_id,
    er.organisation_room_id,
    r.room_number,
    r.room_name
FROM event_refs er
LEFT JOIN stay_refs sr ON sr.reference = er.reference
LEFT JOIN organisation o ON o.id = er.organisation_id
LEFT JOIN organisation_rooms r ON r.id = er.organisation_room_id
WHERE sr.reference IS NULL
ORDER BY er.organisation_id, er.reference;
