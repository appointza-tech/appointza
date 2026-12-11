-- BUG-66 / BUG-69 (Partial): Optional performance indexes for hospitality + customers.
-- DO NOT run automatically — apply manually after EXPLAIN / load review.
-- Date: 2026-04-11
--
-- Room stays live on organisation_rooms.booking JSON + organisation_room_status_events;
-- appointments use appoinment. HospitalitySchemaBootstrap may already create these —
-- IF NOT EXISTS keeps this file safe for SQL-only hosts.

CREATE INDEX IF NOT EXISTS idx_organisation_rooms_org_loc_active
    ON organisation_rooms (organisation_id, organisation_location_id, isactive);

CREATE INDEX IF NOT EXISTS idx_organisation_rooms_status
    ON organisation_rooms (organisation_id, organisation_location_id, status)
    WHERE isactive = TRUE;

CREATE INDEX IF NOT EXISTS idx_room_status_events_org_room_booking_time
    ON organisation_room_status_events (
        organisation_id, organisation_location_id, organisation_room_id, booking_id, occurred_at DESC
    )
    WHERE booking_id <> '';

CREATE INDEX IF NOT EXISTS idx_appoinment_client_org_active_date
    ON appoinment (userid, organisationid, isactive, appoinmentdate DESC);

CREATE INDEX IF NOT EXISTS idx_event_bookings_event_user_active
    ON event_bookings (event_id, user_id, isactive);

-- Customer phone matching used by CRM / WhatsApp inbound (partial; expression index).
CREATE INDEX IF NOT EXISTS idx_users_mobile_digits
    ON users (regexp_replace(COALESCE(mobile, ''), '\D', '', 'g'))
    WHERE mobile IS NOT NULL AND btrim(mobile) <> '';
