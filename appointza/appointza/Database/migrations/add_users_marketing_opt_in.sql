-- BUG-58: marketing consent / unsubscribe for email campaign audiences.
-- DO NOT run automatically — apply manually after review / backup.
-- Until applied, audience queries degrade gracefully (treat all as opted in).

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1
        FROM information_schema.columns
        WHERE table_schema = 'public'
          AND table_name = 'users'
          AND column_name = 'marketing_opt_in'
    ) THEN
        ALTER TABLE users
            ADD COLUMN marketing_opt_in BOOLEAN NOT NULL DEFAULT TRUE;

        COMMENT ON COLUMN users.marketing_opt_in IS
            'When false, exclude from marketing email campaigns (unsubscribe / consent).';
    END IF;
END $$;

CREATE INDEX IF NOT EXISTS idx_users_marketing_opt_in
    ON users (id)
    WHERE marketing_opt_in = FALSE;
