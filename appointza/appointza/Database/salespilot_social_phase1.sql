-- Salespilot Phase 1: social media management tables.
-- Idempotent. All tenant rows are scoped by organisation_id (Appointza organisation.id).
-- Apply: psql "$DATABASE_URL" -f appointza/appointza/Database/salespilot_social_phase1.sql

CREATE EXTENSION IF NOT EXISTS pgcrypto;

CREATE TABLE IF NOT EXISTS social_accounts (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    organisation_id BIGINT NOT NULL,
    network TEXT NOT NULL,
    external_id TEXT NOT NULL,
    display_name TEXT NOT NULL DEFAULT '',
    handle TEXT NOT NULL DEFAULT '',
    avatar_url TEXT NOT NULL DEFAULT '',
    status TEXT NOT NULL DEFAULT 'connected',
    connected_by_user_id BIGINT NULL,
    last_synced_at TIMESTAMPTZ NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT ck_social_accounts_network CHECK (network IN (
        'facebook_page', 'instagram', 'linkedin', 'threads', 'bluesky', 'x', 'tiktok', 'youtube', 'pinterest'
    )),
    CONSTRAINT ck_social_accounts_status CHECK (status IN (
        'connected', 'needs_reconnect', 'revoked', 'disabled'
    )),
    CONSTRAINT uq_social_accounts_org_network_external UNIQUE (organisation_id, network, external_id)
);

CREATE INDEX IF NOT EXISTS idx_social_accounts_org_status
    ON social_accounts (organisation_id, status, network);

CREATE TABLE IF NOT EXISTS social_oauth_tokens (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    social_account_id UUID NOT NULL REFERENCES social_accounts(id) ON DELETE CASCADE,
    access_token_enc BYTEA NOT NULL,
    refresh_token_enc BYTEA NULL,
    dek_wrapped BYTEA NOT NULL,
    scopes TEXT[] NOT NULL DEFAULT '{}',
    access_expires_at TIMESTAMPTZ NULL,
    refresh_expires_at TIMESTAMPTZ NULL,
    rotated_at TIMESTAMPTZ NULL,
    last_refresh_error TEXT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT uq_social_oauth_tokens_account UNIQUE (social_account_id)
);

CREATE INDEX IF NOT EXISTS idx_social_oauth_tokens_access_expiry
    ON social_oauth_tokens (access_expires_at);

CREATE TABLE IF NOT EXISTS social_posts (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    organisation_id BIGINT NOT NULL,
    author_user_id BIGINT NOT NULL,
    body TEXT NOT NULL DEFAULT '',
    status TEXT NOT NULL DEFAULT 'draft',
    scheduled_at TIMESTAMPTZ NULL,
    scheduled_tz TEXT NOT NULL DEFAULT 'Asia/Kolkata',
    campaign_tags TEXT[] NOT NULL DEFAULT '{}',
    created_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT ck_social_posts_status CHECK (status IN (
        'draft', 'scheduled', 'publishing', 'published', 'partially_published', 'failed', 'cancelled'
    ))
);

CREATE INDEX IF NOT EXISTS idx_social_posts_org_status_scheduled
    ON social_posts (organisation_id, status, scheduled_at);

CREATE TABLE IF NOT EXISTS social_post_targets (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    post_id UUID NOT NULL REFERENCES social_posts(id) ON DELETE CASCADE,
    social_account_id UUID NOT NULL REFERENCES social_accounts(id) ON DELETE RESTRICT,
    body_override TEXT NULL,
    network_options JSONB NOT NULL DEFAULT '{}'::jsonb,
    status TEXT NOT NULL DEFAULT 'scheduled',
    idempotency_key TEXT NOT NULL,
    attempt_count INT NOT NULL DEFAULT 0,
    next_attempt_at TIMESTAMPTZ NULL,
    external_post_id TEXT NULL,
    permalink TEXT NULL,
    container_id TEXT NULL,
    last_error_code TEXT NULL,
    last_error_message TEXT NULL,
    published_at TIMESTAMPTZ NULL,
    CONSTRAINT ck_social_post_targets_status CHECK (status IN (
        'scheduled', 'queued', 'publishing', 'published', 'retrying', 'failed', 'skipped'
    )),
    CONSTRAINT uq_social_post_targets_idempotency UNIQUE (idempotency_key)
);

CREATE INDEX IF NOT EXISTS idx_social_post_targets_status_next
    ON social_post_targets (status, next_attempt_at);

CREATE INDEX IF NOT EXISTS idx_social_post_targets_post
    ON social_post_targets (post_id);

CREATE TABLE IF NOT EXISTS social_media_assets (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    organisation_id BIGINT NOT NULL,
    kind TEXT NOT NULL,
    storage_key TEXT NOT NULL,
    public_url TEXT NOT NULL DEFAULT '',
    mime_type TEXT NOT NULL DEFAULT '',
    bytes BIGINT NOT NULL DEFAULT 0,
    width INT NULL,
    height INT NULL,
    duration_ms INT NULL,
    alt_text TEXT NOT NULL DEFAULT '',
    variants JSONB NOT NULL DEFAULT '[]'::jsonb,
    created_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT ck_social_media_assets_kind CHECK (kind IN ('image', 'video', 'gif', 'document'))
);

CREATE INDEX IF NOT EXISTS idx_social_media_assets_org
    ON social_media_assets (organisation_id, created_at DESC);

CREATE TABLE IF NOT EXISTS social_post_media (
    post_id UUID NOT NULL REFERENCES social_posts(id) ON DELETE CASCADE,
    post_target_id UUID NULL REFERENCES social_post_targets(id) ON DELETE CASCADE,
    media_asset_id UUID NOT NULL REFERENCES social_media_assets(id) ON DELETE RESTRICT,
    position INT NOT NULL DEFAULT 0
);

CREATE INDEX IF NOT EXISTS idx_social_post_media_post
    ON social_post_media (post_id, position);

CREATE TABLE IF NOT EXISTS social_publish_attempts (
    id BIGSERIAL PRIMARY KEY,
    post_target_id UUID NOT NULL REFERENCES social_post_targets(id) ON DELETE CASCADE,
    attempt_no INT NOT NULL,
    started_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,
    finished_at TIMESTAMPTZ NULL,
    http_status INT NULL,
    error_class TEXT NULL,
    response_excerpt TEXT NULL,
    CONSTRAINT ck_social_publish_attempts_error_class CHECK (
        error_class IS NULL OR error_class IN ('auth', 'rate_limit', 'validation', 'transient', 'permanent')
    )
);

CREATE INDEX IF NOT EXISTS idx_social_publish_attempts_target
    ON social_publish_attempts (post_target_id, attempt_no);
