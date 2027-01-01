-- Production scale: indexes for heavy list endpoints and public slug lookup.
-- Idempotent. Apply: psql "$DATABASE_URL" -f appointza/appointza/Database/migrations/prod_scale_indexes_and_paging.sql

CREATE INDEX IF NOT EXISTS idx_enquiries_org_created
    ON enquiries (organisation_id, created_at DESC);

CREATE INDEX IF NOT EXISTS idx_files_createdby_active
    ON files (createdby, isactive, id);

CREATE INDEX IF NOT EXISTS idx_appoinment_org_date
    ON appoinment (organisationid, appoinmentdate DESC, id);

CREATE INDEX IF NOT EXISTS idx_appoinment_location_date
    ON appoinment (organisationlocationid, appoinmentdate DESC);

CREATE INDEX IF NOT EXISTS idx_event_bookings_event_created
    ON event_bookings (event_id, created_at DESC);

CREATE INDEX IF NOT EXISTS idx_organisationlocation_customurl
    ON organisationlocation (customurl);

CREATE INDEX IF NOT EXISTS idx_staff_userid_active
    ON staff (userid, isactive);
