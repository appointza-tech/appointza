-- BUG-68: Optional indexes for organisation dashboard stats / room lists.
-- DO NOT run automatically — apply manually after EXPLAIN / load review.
-- Date: 2026-12-11
--
-- HospitalitySchemaBootstrap may already create these — IF NOT EXISTS keeps this
-- file safe for SQL-only hosts that skip the in-process bootstrap path.

CREATE INDEX IF NOT EXISTS idx_appoinment_loc_date
    ON appoinment (organisationlocationid, appoinmentdate);

CREATE INDEX IF NOT EXISTS idx_org_rooms_location
    ON organisation_rooms (organisation_location_id)
    WHERE isactive = TRUE;
