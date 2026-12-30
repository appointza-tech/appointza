-- Nearby places for stays (per organisation location).
-- Owner-entered only; no Google Maps / Places lookup.
-- Idempotent: safe to run more than once.
-- The app also creates this table itself on first use (HospitalitySchemaBootstrap),
-- so running this file by hand is optional.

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
    modifiedon                TIMESTAMP    NOT NULL DEFAULT (NOW() AT TIME ZONE 'UTC'),
    CONSTRAINT chk_org_loc_nearby_place_category CHECK (category IN (
        'attraction', 'temple', 'beach', 'restaurant', 'cafe', 'shopping',
        'bus_stand', 'railway_station', 'airport', 'hospital', 'atm', 'other'
    ))
);

CREATE INDEX IF NOT EXISTS idx_org_loc_nearby_place_location
    ON organisation_location_nearby_place (organisationid, organisationlocationid, sort_order)
    WHERE isactive = TRUE;

COMMENT ON TABLE organisation_location_nearby_place IS
    'Nearby places typed in by the business owner for a stay location (What''s nearby).';
