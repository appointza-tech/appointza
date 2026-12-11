-- BUG-51 (Partial): Link CRM leads (enquiries) to booked customers (users).
-- DO NOT run automatically — apply manually after review / backup.
-- Date: 2026-04-11
--
-- After this column exists, booking/create flows can optionally set user_id when
-- phone/email match. Full Customers↔CRM merge is out of scope until backfill + UI land.

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1
        FROM information_schema.columns
        WHERE table_schema = 'public'
          AND table_name = 'enquiries'
          AND column_name = 'user_id'
    ) THEN
        ALTER TABLE enquiries
            ADD COLUMN user_id BIGINT NULL;

        COMMENT ON COLUMN enquiries.user_id IS
            'Optional link to users.id (booked customer). Null until matched or booking upsert wires it.';
    END IF;
END $$;

CREATE INDEX IF NOT EXISTS idx_enquiries_organisation_user_id
    ON enquiries (organisation_id, user_id)
    WHERE user_id IS NOT NULL;

-- Optional backfill sketch (review before running):
-- UPDATE enquiries e
-- SET user_id = u.id
-- FROM users u
-- WHERE e.user_id IS NULL
--   AND e.mobile IS NOT NULL AND btrim(e.mobile) <> ''
--   AND regexp_replace(COALESCE(e.mobile, ''), '\D', '', 'g') =
--       regexp_replace(COALESCE(u.mobile, ''), '\D', '', 'g')
--   AND length(regexp_replace(COALESCE(u.mobile, ''), '\D', '', 'g')) >= 10;
