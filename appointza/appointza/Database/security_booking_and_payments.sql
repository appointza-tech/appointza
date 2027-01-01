-- Booking capacity is enforced with a transaction-scoped advisory lock in the API.
-- These columns keep payment order ids as text and line the appointment table up
-- with the names the application already uses.

ALTER TABLE appoinment ADD COLUMN IF NOT EXISTS organisationid BIGINT;
DO $$
BEGIN
    IF EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_name = 'appoinment' AND column_name = 'organizationid'
    ) THEN
        UPDATE appoinment
        SET organisationid = organizationid
        WHERE organisationid IS NULL AND organizationid IS NOT NULL;
    END IF;
END $$;

ALTER TABLE appoinment ADD COLUMN IF NOT EXISTS attributes JSONB;
DO $$
BEGIN
    IF EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_name = 'appoinment' AND column_name = 'attributes_json'
    ) THEN
        UPDATE appoinment
        SET attributes = attributes_json
        WHERE attributes IS NULL AND attributes_json IS NOT NULL;
    END IF;
END $$;

ALTER TABLE payment ADD COLUMN IF NOT EXISTS razorpay_order_id TEXT;

CREATE TABLE IF NOT EXISTS payment_checkout_orders (
    id BIGSERIAL PRIMARY KEY,
    razorpay_order_id TEXT NOT NULL UNIQUE,
    organisation_id BIGINT NOT NULL,
    organisation_location_id BIGINT,
    user_id BIGINT NOT NULL,
    appointment_id BIGINT,
    event_id BIGINT,
    amount_paise INTEGER NOT NULL,
    currency TEXT NOT NULL DEFAULT 'INR',
    createdon TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP
);

CREATE INDEX IF NOT EXISTS idx_payment_razorpay_order_id ON payment (razorpay_order_id);
CREATE INDEX IF NOT EXISTS idx_checkout_orders_user ON payment_checkout_orders (user_id, organisation_id);
