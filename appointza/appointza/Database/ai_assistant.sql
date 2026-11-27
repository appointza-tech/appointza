-- Appointza AI Assistant (Phase 1 + 2)
-- Run against the APPOINTZA PostgreSQL database.
-- Tenant boundary: always filter by organisation_id from JWT, never from the client body.

CREATE TABLE IF NOT EXISTS ai_assistant_configs (
    id BIGSERIAL PRIMARY KEY,
    organisation_id BIGINT NOT NULL UNIQUE,
    enabled BOOLEAN NOT NULL DEFAULT TRUE,
    default_language VARCHAR(10) DEFAULT 'en',
    voice_enabled BOOLEAN NOT NULL DEFAULT TRUE,
    assistant_name VARCHAR(100) DEFAULT 'Appointza Assistant',
    settings JSONB NOT NULL DEFAULT '{}',
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS ai_assistant_conversations (
    id UUID PRIMARY KEY,
    organisation_id BIGINT NOT NULL,
    user_id BIGINT NOT NULL,
    title VARCHAR(250),
    status VARCHAR(30) NOT NULL DEFAULT 'active',
    context JSONB NOT NULL DEFAULT '{}',
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS idx_ai_conversations_user
ON ai_assistant_conversations (organisation_id, user_id, updated_at DESC);

CREATE TABLE IF NOT EXISTS ai_assistant_messages (
    id BIGSERIAL PRIMARY KEY,
    conversation_id UUID NOT NULL
        REFERENCES ai_assistant_conversations(id) ON DELETE CASCADE,
    role VARCHAR(20) NOT NULL,
    content TEXT NOT NULL,
    metadata JSONB NOT NULL DEFAULT '{}',
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS idx_ai_messages_conversation
ON ai_assistant_messages (conversation_id, id);

CREATE TABLE IF NOT EXISTS ai_assistant_knowledge (
    id BIGSERIAL PRIMARY KEY,
    organisation_id BIGINT,
    title VARCHAR(250) NOT NULL,
    category VARCHAR(100),
    language VARCHAR(10) DEFAULT 'en',
    source_type VARCHAR(30) NOT NULL DEFAULT 'manual',
    content TEXT NOT NULL,
    enabled BOOLEAN NOT NULL DEFAULT TRUE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS ai_assistant_knowledge_chunks (
    id BIGSERIAL PRIMARY KEY,
    knowledge_id BIGINT NOT NULL
        REFERENCES ai_assistant_knowledge(id) ON DELETE CASCADE,
    organisation_id BIGINT,
    chunk_text TEXT NOT NULL,
    -- Optional OpenAI embedding stored as JSON float array (pgvector can be added later).
    embedding JSONB,
    metadata JSONB NOT NULL DEFAULT '{}'
);

CREATE INDEX IF NOT EXISTS idx_ai_knowledge_chunks_org
ON ai_assistant_knowledge_chunks (organisation_id);

CREATE INDEX IF NOT EXISTS idx_ai_knowledge_chunks_text
ON ai_assistant_knowledge_chunks
USING gin (to_tsvector('english', chunk_text));

CREATE TABLE IF NOT EXISTS ai_assistant_screen_registry (
    id BIGSERIAL PRIMARY KEY,
    organisation_id BIGINT,
    screen_id VARCHAR(100) NOT NULL,
    name VARCHAR(150) NOT NULL,
    description TEXT,
    route VARCHAR(300) NOT NULL,
    keywords TEXT[] NOT NULL DEFAULT '{}',
    permission_code VARCHAR(150),
    enabled BOOLEAN NOT NULL DEFAULT TRUE,
    UNIQUE (organisation_id, screen_id)
);

CREATE TABLE IF NOT EXISTS ai_assistant_action_registry (
    id BIGSERIAL PRIMARY KEY,
    action_id VARCHAR(100) NOT NULL UNIQUE,
    name VARCHAR(150) NOT NULL,
    description TEXT,
    permission_code VARCHAR(150) NOT NULL DEFAULT '',
    requires_confirmation BOOLEAN NOT NULL DEFAULT TRUE,
    enabled BOOLEAN NOT NULL DEFAULT TRUE
);

CREATE TABLE IF NOT EXISTS ai_assistant_feedback (
    id BIGSERIAL PRIMARY KEY,
    conversation_id UUID NOT NULL
        REFERENCES ai_assistant_conversations(id) ON DELETE CASCADE,
    message_id BIGINT REFERENCES ai_assistant_messages(id) ON DELETE SET NULL,
    user_id BIGINT NOT NULL,
    rating SMALLINT NOT NULL CHECK (rating BETWEEN 1 AND 5),
    comments TEXT,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS ai_assistant_audit_logs (
    id BIGSERIAL PRIMARY KEY,
    organisation_id BIGINT NOT NULL,
    user_id BIGINT NOT NULL,
    conversation_id UUID,
    action_id VARCHAR(100),
    action_arguments JSONB NOT NULL DEFAULT '{}',
    result VARCHAR(30),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS idx_ai_audit_org
ON ai_assistant_audit_logs (organisation_id, created_at DESC);

-- Global screen registry (organisation_id NULL = shared)
INSERT INTO ai_assistant_screen_registry
    (organisation_id, screen_id, name, description, route, keywords, permission_code)
SELECT NULL, v.screen_id, v.name, v.description, v.route, v.keywords, v.permission_code
FROM (VALUES
    ('dashboard', 'Home / Dashboard', 'Organisation home dashboard', '/organization/dashboard',
     ARRAY['home','dashboard','overview']::text[], 'editandviewDashboard'),
    ('bookings', 'Bookings', 'Appointments and bookings calendar', '/organization/appointments',
     ARRAY['booking','bookings','appointment','appointments','calendar','schedule']::text[], 'editandviewAppointments'),
    ('clients', 'Customers', 'Client and customer list', '/organization/clients',
     ARRAY['client','clients','customer','customers','people']::text[], 'editandviewClients'),
    ('services', 'Services / Catalogue', 'Services and catalogue management', '/organization/services',
     ARRAY['service','services','catalogue','catalog','product']::text[], 'editandviewCreateService'),
    ('crm', 'CRM', 'CRM inbox and leads workspace', '/organization/crm',
     ARRAY['crm','inbox','whatsapp','lead','leads']::text[], 'editandviewClients'),
    ('reports', 'Reports', 'Organisation reports', '/organization/reports',
     ARRAY['report','reports','analytics','sales']::text[], ''),
    ('profile', 'Account & Settings', 'Organisation profile and settings', '/organization/profile',
     ARRAY['profile','settings','account','timing','payment']::text[], ''),
    ('staff', 'Staff', 'Staff management', '/organization/staff',
     ARRAY['staff','employee','employees','team']::text[], ''),
    ('assets', 'Assets', 'Organisation media assets', '/organization/assets',
     ARRAY['asset','assets','image','images','media']::text[], ''),
    ('hospitality', 'Hospitality', 'Rooms and hospitality content', '/organization/hospitality',
     ARRAY['hospitality','room','rooms','hotel']::text[], ''),
    ('timing', 'Timing', 'Business hours and timing', '/organization/timing',
     ARRAY['timing','hours','schedule','open','close']::text[], ''),
    ('leads', 'Leads', 'Enquiry and lead list', '/organization/leads',
     ARRAY['lead','leads','enquiry','enquiries']::text[], 'editandviewClients')
) AS v(screen_id, name, description, route, keywords, permission_code)
WHERE NOT EXISTS (
    SELECT 1 FROM ai_assistant_screen_registry r
    WHERE r.organisation_id IS NULL AND r.screen_id = v.screen_id
);

INSERT INTO ai_assistant_action_registry (action_id, name, description, permission_code, requires_confirmation)
VALUES
    ('navigate_screen', 'Navigate to screen', 'Open a registered Appointza screen', '', false)
ON CONFLICT (action_id) DO NOTHING;

-- Seed global help articles + chunks (idempotent by title for global docs)
INSERT INTO ai_assistant_knowledge
    (organisation_id, title, category, language, source_type, content, enabled)
SELECT NULL, v.title, v.category, v.language, 'manual', v.content, TRUE
FROM (VALUES
    ('How to add a customer', 'clients', 'en',
     'To add a customer in Appointza: 1) Open Customers from the sidebar (or ask the assistant to open customers). 2) Click Add Customer / New Client. 3) Enter name and mobile number. 4) Optionally add email and notes. 5) Save. The customer then appears in the Customers list and can be selected when creating bookings.'),
    ('How to create a booking', 'bookings', 'en',
     'To create a booking: 1) Open Bookings (Appointments). 2) Choose a date and time slot, or open a client and use Book Appointment. 3) Select the customer. 4) Select the service. 5) Confirm staff/location if required. 6) Save the booking. If a slot is full, choose another time.'),
    ('How to create a service', 'services', 'en',
     'To create a service: 1) Open Services / Catalogue from the sidebar. 2) Click Add Service. 3) Enter service name, duration, and price. 4) Set availability if needed. 5) Save. The service can then be used in bookings.'),
    ('Appointza assistant overview', 'general', 'en',
     'I am the Appointza Assistant. I can open screens (Customers, Bookings, Services, CRM, Reports, Settings), explain how to complete tasks, and answer questions about Appointza. Ask things like "Open customers" or "How do I add a customer?"'),
    ('எப்படி வாடிக்கையாளரை சேர்ப்பது', 'clients', 'ta',
     'Appointza-வில் வாடிக்கையாளரை சேர்க்க: 1) Customers பக்கத்தை திறக்கவும். 2) Add Customer அழுத்தவும். 3) பெயர் மற்றும் மொபைல் எண் உள்ளிடவும். 4) Save செய்யவும்.')
) AS v(title, category, language, content)
WHERE NOT EXISTS (
    SELECT 1 FROM ai_assistant_knowledge k
    WHERE k.organisation_id IS NULL AND k.title = v.title
);

INSERT INTO ai_assistant_knowledge_chunks (knowledge_id, organisation_id, chunk_text, metadata)
SELECT k.id, k.organisation_id, k.content,
       jsonb_build_object('title', k.title, 'language', k.language)
FROM ai_assistant_knowledge k
WHERE k.organisation_id IS NULL
  AND NOT EXISTS (
      SELECT 1 FROM ai_assistant_knowledge_chunks c WHERE c.knowledge_id = k.id
  );
