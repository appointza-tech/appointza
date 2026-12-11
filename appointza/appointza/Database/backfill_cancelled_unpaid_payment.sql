-- BUG-10: Backfill cancelled unpaid stays so outstanding balance is cleared.
-- Owner-run only — do NOT execute from the agent.
--
-- Room stays store payment JSON on organisation_rooms.booking.stays[].
-- For each cancelled stay with unpaid balance, set payment.balance = 0.

-- Preview (optional):
-- SELECT id, room_number, booking
-- FROM organisation_rooms
-- WHERE isactive = TRUE
--   AND booking IS NOT NULL
--   AND booking::text ILIKE '%cancelled%';

UPDATE organisation_rooms r
SET
    booking = jsonb_set(
        COALESCE(r.booking::jsonb, '{}'::jsonb),
        '{stays}',
        (
            SELECT COALESCE(jsonb_agg(
                CASE
                    WHEN LOWER(COALESCE(s.stay->>'status', '')) = 'cancelled'
                         AND COALESCE(NULLIF(s.stay->'payment'->>'balance', '')::numeric, 0) > 0
                    THEN jsonb_set(
                        s.stay,
                        '{payment,balance}',
                        '0'::jsonb,
                        true
                    )
                    ELSE s.stay
                END
            ), '[]'::jsonb)
            FROM jsonb_array_elements(
                CASE
                    WHEN jsonb_typeof(COALESCE(r.booking::jsonb->'stays', '[]'::jsonb)) = 'array'
                        THEN r.booking::jsonb->'stays'
                    ELSE '[]'::jsonb
                END
            ) AS s(stay)
        )
    ),
    updated_at = CURRENT_TIMESTAMP
WHERE r.isactive = TRUE
  AND r.booking IS NOT NULL
  AND jsonb_typeof(COALESCE(r.booking::jsonb->'stays', '[]'::jsonb)) = 'array'
  AND EXISTS (
        SELECT 1
        FROM jsonb_array_elements(r.booking::jsonb->'stays') s(stay)
        WHERE LOWER(COALESCE(s.stay->>'status', '')) = 'cancelled'
          AND COALESCE(NULLIF(s.stay->'payment'->>'balance', '')::numeric, 0) > 0
  );

-- Appointments: no separate payment balance column (only ispaid).
-- Cancelled + unpaid is expressed as statuscode=CANCELLED and ispaid=false.
-- No appointment payment backfill required; frontend must treat CANCELLED as "Not required".
