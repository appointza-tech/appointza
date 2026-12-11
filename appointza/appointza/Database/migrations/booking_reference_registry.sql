-- BUG-17: Unique hospitality booking reference registry.
-- DO NOT run automatically — review then apply manually after backup.
-- Also created at runtime by HospitalitySchemaBootstrap.EnsureSchemaTransaction.
-- Date: 2026-12-11

CREATE TABLE IF NOT EXISTS hospitality_booking_references (
    reference                  TEXT         PRIMARY KEY,
    booking_guid               TEXT         NOT NULL DEFAULT '',
    organisation_id            BIGINT,
    organisation_location_id   BIGINT,
    organisation_room_id       BIGINT,
    created_at                 TIMESTAMP    NOT NULL DEFAULT (NOW() AT TIME ZONE 'UTC')
);

CREATE INDEX IF NOT EXISTS idx_hospitality_booking_refs_org
    ON hospitality_booking_references (organisation_id, organisation_location_id);
