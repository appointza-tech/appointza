-- BUG-56 (Partial): Optional seed for WhatsApp automation rule presets.
-- DO NOT run automatically — owner must plug in real connection_id + template_id.
-- Date: 2026-04-11
--
-- Creates DISABLED example rules so operators can enable after wiring Meta templates.
-- Replace :organisation_id, :whatsapp_connection_id, :message_template_id before running.

/*
INSERT INTO whatsapp_automation_rules (
    organisation_id,
    name,
    trigger_type,
    whatsapp_connection_id,
    message_template_id,
    is_enabled,
    purpose,
    delay_minutes,
    reminder_offset_minutes,
    timezone,
    variable_mapping,
    version,
    created_at,
    updated_at
)
SELECT
    :organisation_id,
    v.name,
    v.trigger_type,
    :whatsapp_connection_id,
    :message_template_id,
    FALSE,
    'utility',
    v.delay_minutes,
    v.reminder_offset_minutes,
    'Asia/Kolkata',
    '[]',
    1,
    NOW(),
    NOW()
FROM (
    VALUES
        ('Booking created thank-you', 'booking_created', 0, NULL::int),
        ('Booking reminder (24h)', 'booking_reminder', 0, 1440),
        ('Event reminder (24h)', 'event_reminder', 0, 1440)
) AS v(name, trigger_type, delay_minutes, reminder_offset_minutes)
WHERE NOT EXISTS (
    SELECT 1
    FROM whatsapp_automation_rules r
    WHERE r.organisation_id = :organisation_id
      AND r.name = v.name
);
*/

-- Prefer creating disabled presets from CRM → WhatsApp Automations empty-state UI.
