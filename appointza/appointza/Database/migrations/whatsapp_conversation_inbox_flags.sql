-- BUG-54: WhatsApp inbox archive / spam / block flags on conversations.
-- Safe to re-run. Apply manually after review.

ALTER TABLE whatsapp_conversations
    ADD COLUMN IF NOT EXISTS is_archived BOOLEAN NOT NULL DEFAULT FALSE;

ALTER TABLE whatsapp_conversations
    ADD COLUMN IF NOT EXISTS is_spam BOOLEAN NOT NULL DEFAULT FALSE;

ALTER TABLE whatsapp_conversations
    ADD COLUMN IF NOT EXISTS is_blocked BOOLEAN NOT NULL DEFAULT FALSE;

CREATE INDEX IF NOT EXISTS idx_wa_conversations_org_inbox_active
    ON whatsapp_conversations (organisation_id, last_message_at DESC NULLS LAST)
    WHERE is_archived = FALSE AND is_spam = FALSE AND is_blocked = FALSE;

COMMENT ON COLUMN whatsapp_conversations.is_archived IS 'Hidden from default inbox; shown under Archived filter.';
COMMENT ON COLUMN whatsapp_conversations.is_spam IS 'Marked spam; excluded from default inbox.';
COMMENT ON COLUMN whatsapp_conversations.is_blocked IS 'Blocked contact; excluded from default inbox.';