-- WhatsApp drip follow-up sequences (multi-step template sends with enrollment tracking).

CREATE TABLE IF NOT EXISTS whatsapp_drip_sequences (
    id BIGSERIAL PRIMARY KEY,
    organisation_id BIGINT NOT NULL,
    whatsapp_connection_id BIGINT NOT NULL REFERENCES whatsapp_connections(id) ON DELETE RESTRICT,
    name VARCHAR(200) NOT NULL,
    status VARCHAR(40) NOT NULL DEFAULT 'draft', -- draft | active | paused | archived
    category VARCHAR(60) NOT NULL DEFAULT 'marketing',
    daily_send_limit INT NOT NULL DEFAULT 40,
    created_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP
);

CREATE INDEX IF NOT EXISTS idx_wa_drip_sequences_org_status
    ON whatsapp_drip_sequences (organisation_id, status, created_at DESC);

CREATE TABLE IF NOT EXISTS whatsapp_drip_sequence_steps (
    id BIGSERIAL PRIMARY KEY,
    sequence_id BIGINT NOT NULL REFERENCES whatsapp_drip_sequences(id) ON DELETE CASCADE,
    step_index INT NOT NULL,
    delay_days INT NOT NULL DEFAULT 0,
    message_template_id BIGINT NOT NULL REFERENCES message_templates(id) ON DELETE RESTRICT,
    variable_mapping_json TEXT NOT NULL DEFAULT '[]',
    CONSTRAINT uq_wa_drip_step_index UNIQUE (sequence_id, step_index)
);

CREATE INDEX IF NOT EXISTS idx_wa_drip_steps_sequence
    ON whatsapp_drip_sequence_steps (sequence_id, step_index ASC);

CREATE TABLE IF NOT EXISTS whatsapp_drip_enrollments (
    id BIGSERIAL PRIMARY KEY,
    sequence_id BIGINT NOT NULL REFERENCES whatsapp_drip_sequences(id) ON DELETE CASCADE,
    organisation_id BIGINT NOT NULL,
    lead_id BIGINT NULL,
    enquiry_id BIGINT NULL,
    display_name VARCHAR(200) NOT NULL DEFAULT '',
    phone_normalized VARCHAR(40) NOT NULL,
    current_step INT NOT NULL DEFAULT 0,
    next_send_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,
    status VARCHAR(40) NOT NULL DEFAULT 'active', -- active | replied | opted_out | completed | failed | cancelled
    last_sent_at TIMESTAMPTZ NULL,
    last_error TEXT NOT NULL DEFAULT '',
    lease_owner VARCHAR(120) NOT NULL DEFAULT '',
    lease_until TIMESTAMPTZ NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP
);

CREATE UNIQUE INDEX IF NOT EXISTS uq_wa_drip_enrollment_seq_lead
    ON whatsapp_drip_enrollments (sequence_id, lead_id)
    WHERE lead_id IS NOT NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_wa_drip_enrollment_seq_phone
    ON whatsapp_drip_enrollments (sequence_id, phone_normalized)
    WHERE btrim(phone_normalized) <> '';

CREATE INDEX IF NOT EXISTS idx_wa_drip_enrollments_due
    ON whatsapp_drip_enrollments (status, next_send_at ASC)
    WHERE status = 'active';

CREATE INDEX IF NOT EXISTS idx_wa_drip_enrollments_org_phone
    ON whatsapp_drip_enrollments (organisation_id, phone_normalized, status);