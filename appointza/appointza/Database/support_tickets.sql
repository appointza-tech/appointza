-- Support tickets raised from the in-app assistant chat.
-- Run against the APPOINTZA PostgreSQL database.

CREATE TABLE IF NOT EXISTS support_tickets (
    id BIGSERIAL PRIMARY KEY,
    organisation_id BIGINT NOT NULL,
    user_id BIGINT NOT NULL,
    conversation_id UUID NULL,
    module VARCHAR(100) NOT NULL,
    what_tried TEXT NOT NULL,
    details TEXT NOT NULL DEFAULT '',
    screen_id VARCHAR(100),
    current_url VARCHAR(500),
    status VARCHAR(30) NOT NULL DEFAULT 'open',
    resolved_at TIMESTAMPTZ NULL,
    resolved_by BIGINT NULL,
    resolver_notes TEXT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT support_tickets_status_chk CHECK (status IN ('open', 'resolved'))
);

CREATE INDEX IF NOT EXISTS idx_support_tickets_status_created
ON support_tickets (status, created_at DESC);

CREATE INDEX IF NOT EXISTS idx_support_tickets_org
ON support_tickets (organisation_id, created_at DESC);

CREATE INDEX IF NOT EXISTS idx_support_tickets_user
ON support_tickets (user_id, created_at DESC);
