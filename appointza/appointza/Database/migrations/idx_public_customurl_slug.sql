-- Speed public subdomain lookup. The live query normalises customurl with
-- REGEXP_REPLACE/SPLIT_PART, so the raw customurl index cannot be used.
-- Idempotent and additive. Does not change organisation rows.
-- Apply: sudo -u postgres psql -d APPOINTZA -f appointza/appointza/Database/migrations/idx_public_customurl_slug.sql

CREATE INDEX IF NOT EXISTS idx_organisationlocation_customurl_slug
    ON organisationlocation (
        LOWER(
            REGEXP_REPLACE(
                SPLIT_PART(
                    SPLIT_PART(
                        REGEXP_REPLACE(TRIM(customurl), '^https?://', '', 'i'),
                        '/', 1
                    ),
                    '.', 1
                ),
                '[^a-z0-9]', '', 'g'
            )
        )
    )
    WHERE isactive = true
      AND customurl IS NOT NULL
      AND TRIM(customurl) <> '';
