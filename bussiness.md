# Appointza business logic and Salespilot (Social)

This document describes how Appointza works as a multi-tenant booking product, how Owner / Staff / Customer access differs, how screens connect, and how the Phase 1 Salespilot social module sits on top of that model.

Related: [SCREENS.md](./SCREENS.md), [README.md](./README.md).

---

## 1. What Appointza does

Appointza is a multi-tenant booking and operations platform for Indian service businesses (salons, spas, clinics, workshops, turf, event hosts, hospitality).

| Party | Job |
|-------|-----|
| Customer / User | Discover a business, book a service / event / stay, pay the organisation, manage their own bookings |
| Organisation owner | Run catalogue, hours, staff, CRM, website, payments, billing |
| Staff | Day-to-day work at one location, limited by `editandview*` flags |
| Platform | SaaS plans / credit wallet, OTP, WhatsApp, push |

Public booking URLs use the location slug: `https://<slug>.appointza.com`.

---

## 2. Role model

Appointza identity is carried in the JWT / `user_context`:

| Role | How it is recognised | Workspace |
|------|----------------------|-----------|
| **Owner** | `organisationid > 0`, `isStaff = false` | `/organization/*` with full access |
| **Staff** | `organisationlocationid > 0` and `organisationid = 0`, `isStaff = true` | `/organization/*` filtered by permission flags |
| **Customer / User** | both organisation and location ids are 0 | `/user/*` and public booking pages only |
| **Super admin** | `isfactory` / `issuperadmin` | `/super-admin/*`; may assume an organisation |

Staff permissions are one boolean per area (`UsersPermissionData`):

- `editandviewDashboard`
- `editandviewAppointments`
- `editandviewEvents`
- `editandviewCreateService`
- `editandviewCreateEvent`
- `editandviewClients` (also gates CRM, WhatsApp, email campaigns)
- `editandviewBusinessHours`
- `editandviewStaffManagement`
- `editandviewLocationManagement`
- `editandviewTemplates`
- `editandviewPaymentSettings`
- `editandviewBusinessvalues`
- `editandviewSocial` (**Salespilot**: view accounts, compose, schedule, calendar, retry)

These flags are stored on the user, packed into the JWT `permissionhex`, and checked again in the organisation layout. Owners ignore the flags and have full access. Customers never enter `/organization/*`.

Backend rule used everywhere: **never trust a client-supplied organisation id**. Owner org comes from the JWT. Staff org is resolved from `organisationlocation.organisationid` for the staff member’s location. Customer tokens have no organisation and are rejected by Social APIs.

### Access matrix

| Capability | Owner | Staff | Customer |
|------------|-------|-------|----------|
| Public booking site `<slug>.appointza.com` | Yes | Yes | Yes |
| Customer portal `/user/*` | If they switch mode | No | Yes |
| Org dashboard / bookings / catalogue | Full | Only granted flags | Blocked |
| CRM / WhatsApp / email | Full | `editandviewClients` | Blocked |
| Staff permission admin | Full | Only with `editandviewStaffManagement` | Blocked |
| Payment settings / billing wallet | Full | Payment flag for gateway screens | Blocked |
| Social calendar / composer / drafts | Full | `editandviewSocial` | Blocked |
| Connect / disconnect OAuth, Bluesky app password, sandbox connect | Full | **Blocked** (owner-only) | Blocked |
| View connected account health | Full | `editandviewSocial` | Blocked |

Frontend guards:

- `ProtectedRouteWrapper` requires login.
- `OrganizationLayout` sends `userType === "user"` to `/user/dashboard`.
- Staff without the mapped `editandview*` flag see Access Denied.
- `/organization/social/*` maps to `editandviewSocial`.

Backend guards:

- `[Authenticate]` requires a valid JWT user.
- Social services call `SocialAccess.Require(...)`.
- Customer → 403. Staff without `editandviewSocial` → 403. Staff OAuth manage → 403. Owner → allow.

---

## 3. Cross-screen connection map

```
Register / Login
    ├─ Customer → /user/dashboard → book service/event/room → pay Razorpay → reviews
    └─ Owner → onboarding (domain → catalogue → timing → website)
                 ├─ Dashboard (today’s bookings, public links)
                 ├─ Bookings calendar (services + events + stays)
                 ├─ Catalogue / Timing / Hospitality
                 ├─ Customers + CRM (leads, WhatsApp inbox, campaigns, drips)
                 ├─ Social / Salespilot (accounts, composer, content calendar)
                 ├─ Website templates + Assets + custom slug
                 ├─ Staff + permissions
                 └─ Profile: payments, loyalty, billing wallet
```

Important links Salespilot reuses:

- Booking URL comes from `organisationlocation.customurl` → `https://<slug>.appointza.com`.
- Composer **Insert Booking Link** and promo chips pull that URL plus recent services and events.
- Social sits in the same organisation shell, sidebar, bottom nav, and ⌘K screen search as Bookings / CRM / Assets.
- Media upload reuses Appointza `FilesService` storage; live Instagram publishing still needs a **public** media URL (S3).

---

## 4. Salespilot Phase 1 screens

| Route | Who | What to do |
|-------|-----|------------|
| `/organization/social/accounts` | Owner full; staff with Social can view health | Connect Facebook Page, Instagram, LinkedIn, Threads, Bluesky. Owner disconnects / toggles. OAuth callback returns here with `?oauth=connected` or `error`. |
| `/organization/social/compose` | Owner or staff with Social | Pick accounts, write caption, optional per-network override, insert booking link, attach media + alt text, save draft / schedule (`Asia/Kolkata`) / publish now. |
| `/organization/social/calendar` | Owner or staff with Social | Month, week, list. Open a post for per-network status, permalink, error, reschedule, **Retry Failed**. |

SQL migration: `appointza/appointza/Database/salespilot_social_phase1.sql`  
The API also creates the same tables on first Social request (`SocialSchemaBootstrap`).

All social tables are scoped by `organisation_id` (= Appointza `organisation.id`). `workspace_id` from a standalone Salespilot design maps 1:1 onto that organisation id.

---

## 5. OAuth and token lifecycle

1. Owner starts connect. API signs state with org id, user id, network, nonce, expiry.
2. Browser goes to Meta / LinkedIn, or Bluesky uses handle + app password.
3. Callback verifies state, exchanges the code, upserts `social_accounts`, stores tokens in `social_oauth_tokens`.
4. Tokens are envelope-encrypted: random AES-GCM data key per record, DEK wrapped by `ApplicationSettings:salespilot:token_master_key` or `SALESPILOT_TOKEN_MASTER_KEY`.
5. APIs never return raw access/refresh tokens.
6. Refresh worker renews tokens before expiry. If a token cannot be refreshed, the account becomes `needs_reconnect`.
7. Auth errors during publish also mark `needs_reconnect`.
8. Disconnect sets `revoked` and deletes token rows.

If Meta/LinkedIn client ids are missing, connect falls back to **sandbox** accounts so local compose/schedule/publish can be tested. Set `salespilot:sandbox_mode` to force dry-run publishes.

Development/Testing may use a built-in vault fallback. Production refuses to start token storage without a real master key.

### Config keys for live publishing

| Key | Purpose |
|-----|---------|
| `SALESPILOT_TOKEN_MASTER_KEY` or `ApplicationSettings:salespilot:token_master_key` | Envelope master key |
| `ApplicationSettings:salespilot:meta_app_id` / `meta_app_secret` | Facebook Pages, Instagram, Threads |
| `ApplicationSettings:salespilot:linkedin_client_id` / `linkedin_client_secret` | LinkedIn |
| `ApplicationSettings:salespilot:linkedin_version` | `Linkedin-Version` header (default `202411`) |
| `ApplicationSettings:salespilot:oauth_redirect_uri` | Must match the Meta/LinkedIn app callback, typically `https://appointza.com/api/social/oauth/callback` |
| Bluesky | Per-account handle + app password (no platform client id) |

---

## 6. Publishing state machine

**Post:** `draft` → `scheduled` → `publishing` → `published` | `partially_published` | `failed` | `cancelled`

**Target:** `scheduled` → `queued` → `publishing` → `published` | `retrying` | `failed` | `skipped`

Rules:

- Scheduler claims due targets with PostgreSQL `FOR UPDATE SKIP LOCKED`.
- If `external_post_id` is already set, the network is not called again.
- Retry Failed re-queues **only** `failed` targets with an empty `external_post_id`. Published targets stay published.
- Errors classify as `auth`, `rate_limit`, `validation`, `transient`, `permanent`.
- Retryable classes use exponential backoff with jitter.
- Parent status is rolled up from targets (`published` / `partially_published` / `failed`).
- Every network call writes a `social_publish_attempts` row.

---

## 7. Platform constraints (Phase 1)

| Network | Notes |
|---------|--------|
| Facebook Pages | Graph `/{page-id}/feed`. Page token from `/me/accounts`. |
| Instagram Business/Creator | Two-step container + `media_publish`. Caption 2200, media required, 30 hashtags. Needs a public media URL. |
| LinkedIn | Posts API + `Linkedin-Version`. Commentary 3000. |
| Threads | Container + publish. 500 characters. |
| Bluesky | AT Protocol session; 300 graphemes; URLs become rich-text facets. |
| X | Schema-ready only. Free posts are 280 weighted chars; **API is pay-per-use**. |
| TikTok / YouTube / Pinterest | Schema-ready; adapters are Phase 2. |

Caption counters use graphemes (not UTF-16 code units) so emoji count as users expect.

Default schedule timezone is `Asia/Kolkata`; `scheduled_at` is stored in UTC.

---

## 8. Apply the migrations

```bash
psql "$DATABASE_URL" -f appointza/appointza/Database/salespilot_social_phase1.sql
psql "$DATABASE_URL" -f appointza/appointza/Database/migrations/prod_scale_indexes_and_paging.sql
```

Then set the Salespilot config keys and restart the API so the publish and token-refresh workers start.

---

## 9. Production scale notes

- Staff login now treats `isStaff` / location-without-org as an organisation workspace user. Backend request context resolves the staff organisation from `staff` / `organisationlocation`.
- Heavy Select endpoints (`Enquiry`, `Files`, `Appoinment`, `EventBooking`) apply default/max page sizes. `Files/Select` returns metadata only.
- ASP.NET Core rate limiting is on by default and disabled in the `Testing` environment. Auth/OTP is strict; public booking writes are moderate; dashboard reads are generous.
- Public `<slug>.appointza.com` lookups use a 60s in-process memory cache and invalidate on organisation or location updates. Redis is not used.
- Media can go to S3-compatible storage (AWS S3 or Cloudflare R2). If keys are empty, uploads stay on the existing local/DB files path.

### S3 / R2 config

| Key | Purpose |
|-----|---------|
| `ApplicationSettings:media_storage:bucket` | Bucket name |
| `ApplicationSettings:media_storage:access_key` / `secret_key` | Object storage credentials |
| `ApplicationSettings:media_storage:endpoint` | R2/S3-compatible endpoint |
| `ApplicationSettings:media_storage:region` | Region or `auto` for R2 |
| `ApplicationSettings:media_storage:public_base_url` | Public CDN origin |
| `ApplicationSettings:media_storage:path_prefix` | Key prefix, default `appointza` |
| `RateLimiting:Enabled` | Set `false` to disable rate limiting |
