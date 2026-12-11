# P0 security deploy notes (BUG-01 … BUG-06, BUG-11)

Apply these on the production host after shipping the API build that includes the P0 code fixes. Do **not** put secrets in git.

## 1. Environment and Swagger (BUG-02)

- Run the service with `ASPNETCORE_ENVIRONMENT=Production`.
- Keep `Swagger:Enabled` **false** (default in `appsettings.example.json`). Only set it `true` on a locked-down developer box.
- After deploy, confirm:
  - `GET /swagger/index.html` → 404 (nginx and/or app)
  - `GET /swagger/v1/swagger.json` → 404

## 2. CORS (BUG-01)

- ASP.NET owns CORS via `CorsOriginChecker`. **Do not** add `Access-Control-*` headers in nginx.
- Optional config:

```json
"Cors": {
  "ExtraOrigins": [],
  "AllowedHosts": []
}
```

- Verified custom domains are loaded from `organisationlocation.customurl` (active + verified hostnames) and cached for 60 seconds.
- Confirm a hostile preflight has **no** `Access-Control-Allow-Origin`:

```bash
curl -si -X OPTIONS https://appointza.com/api/Auth/login \
  -H 'Origin: https://evil.example' \
  -H 'Access-Control-Request-Method: POST' \
  -H 'Access-Control-Request-Headers: authorization,content-type'
```

## 3. Security headers + nginx (BUG-04, BUG-05, BUG-63, BUG-64)

1. Copy `deploy/nginx/security-headers.conf` → `/etc/nginx/snippets/security-headers.conf`
2. Install/adapt `deploy/nginx/appointza.conf` (www→apex 301, `/api/` before SPA, swagger 404, `api.appointza.com` API-only, gzip notes).
3. Ensure `map $http_upgrade $connection_upgrade` exists in `http {}` if using WebSockets.
4. `sudo nginx -t && sudo systemctl reload nginx`
5. Certbot (if needed):  
   `certbot --nginx -d appointza.com -d www.appointza.com -d api.appointza.com`
6. Check headers: `curl -sI https://appointza.com/`

The API also adds the same headers via `SecurityHeadersMiddleware` (HSTS only when the request is HTTPS / `X-Forwarded-Proto=https`).

## 4. API JSON 404 (BUG-05)

- App maps `MapFallback("/api/{**slug}", …)` **before** SPA `MapFallbackToFile`.
- Nginx `location /api/` must sit above `location /` and must **not** use `error_page … /index.html`.
- Confirm: `curl -si https://appointza.com/api/does-not-exist` → `404` + `application/json`.

## 5. Health endpoints (BUG-11)

| Path | Meaning |
|------|---------|
| `/health/live` | Process up (no dependency checks) |
| `/health/ready` | PostgreSQL (`ready` tag) only |
| `/health` | Same as ready (optional redis/whatsapp/campusza do not fail it) |

Point uptime probes at `/health/live` or `/health/ready`. Responses are minimal JSON (`status` only) — no connection strings or exception text.

## 6. Public key restrictions — VERIFY in Google Cloud (BUG-06)

Restrictions **cannot** be verified from application code. In Google Cloud Console → APIs & Services → Credentials:

| Key | Where it appears | Required restrictions |
|-----|------------------|------------------------|
| Google Maps JS / Places | `appointza-ui-canvas/public/config.js` (`googleMapsApiKey`) | HTTP referrers: `https://appointza.com/*`, `https://*.appointza.com/*` (+ verified custom domains); API restriction to Maps JS / Places |
| Firebase web `apiKey` | `appointza-ui-canvas/public/firebase-messaging-sw.js` | Referrer + API restrictions to Firebase Installations / FCM as used |
| VAPID **public** key | `config.js` (`vapidKey`) | Public by design; keep the **private** VAPID key and FCM **server** key only on the server |

Also set a billing alert on the Maps key.

### Code grep findings (this repo)

- `config.js`: public Maps key, VAPID **public** key, Razorpay **key id** only — no `keySecret` / private key material.
- `firebase-messaging-sw.js`: Firebase web client config (`apiKey`, project/sender/app ids) — no service-account JSON, no FCM server key, no private key.
- No `fbm-sw.js` file present; the service worker is `firebase-messaging-sw.js`.
- Confirm server-only secrets stay in `appsettings.json` / env (JWT, Razorpay secret, Meta app secret, FCM server key) and are never published under `wwwroot`.

## 7. Safe errors (BUG-03)

- Production unhandled errors return `{ title, traceId }` without exception text.
- `AppException` still returns the intentional client message.
- Auth login/register/OTP/etc. no longer echo `ex.Message` for unexpected failures.
- Controllers use `ApiErrorResponse.FromCaught` / `MessageOrSafe` so framework/DB messages stay server-side while validation/`AppException` messages remain client-visible.
- Email log retry: `POST /api/crm/email/campaigns/outbound/{id}/retry` (org-scoped).

## Quick checklist

- [ ] `ASPNETCORE_ENVIRONMENT=Production`
- [ ] `Swagger:Enabled=false`
- [ ] nginx snippet + site config reloaded; certbot OK
- [ ] Hostile CORS origin refused; good org subdomain allowed
- [ ] `/api/does-not-exist` → JSON 404
- [ ] `/health/ready` → 200 when DB is up
- [ ] Security headers present on HTML and API
- [ ] GCP Maps / Firebase / VAPID restrictions reviewed manually

---

# P4 CRM + P5 SEO / hosting (BUG-46 … BUG-69)

Ship the UI + API build that includes CRM feature gates, WhatsApp UX timeouts, email audience `customers_with_email`, SEO static files, and nginx updates. **Do not auto-run SQL migrations** below — apply manually after review.

## 8. CRM feature gates (BUG-46 … BUG-50, BUG-59)

- No server step. UI hides Pipeline / Tasks / CRM Dashboard / Find businesses (super-admin only for discovery).
- Routes redirect: `/organization/crm` → contacts; `pipeline` / `tasks` → contacts; `settings` / `segments` / `whatsapp/settings` → profile or contacts.
- Confirm after deploy: org CRM menu no longer shows Pipeline / Tasks / Find businesses (unless logged in as super-admin).

## 9. Optional DB migrations — do not run from CI (BUG-51, BUG-54, BUG-58, BUG-66)

Files (owner applies):

| File | Purpose |
|------|---------|
| `appointza/appointza/Database/migrations/add_enquiries_client_user_id_link.sql` | `enquiries.user_id` link to `users` (Customers↔CRM) |
| `appointza/appointza/Database/migrations/whatsapp_conversation_inbox_flags.sql` | `is_archived` / `is_spam` / `is_blocked` on WhatsApp conversations (BUG-54) |
| `appointza/appointza/Database/migrations/add_users_marketing_opt_in.sql` | `users.marketing_opt_in` for email unsubscribe (BUG-58) |
| `appointza/appointza/Database/migrations/idx_room_bookings_customers_performance.sql` | Hospitality / appointment / phone indexes |
| `appointza/appointza/Database/whatsapp_automation_presets_seed.sql` | Optional disabled automation presets (prefer UI “Enable presets”) |

Until these migrations are applied, APIs degrade gracefully (inbox filters ignore missing columns; audiences treat everyone as opted in).

```bash
# Example only — review first
psql "$DATABASE_URL" -f appointza/appointza/Database/migrations/add_enquiries_client_user_id_link.sql
psql "$DATABASE_URL" -f appointza/appointza/Database/migrations/idx_room_bookings_customers_performance.sql
```

After `enquiries.user_id` exists, a follow-up can wire booking create → upsert; that is **not** in this release.

## 10. WhatsApp / Graph timeouts (BUG-53, BUG-55, BUG-67)

- Frontend: 25s axios timeouts + Retry on inbox chats/messages and templates.
- Backend: `WhatsAppCloudApiClient` HttpClient timeout = 30s (`ServicesConfiguration`).
- No Redis/memory cache for Graph metadata in this pass — measure latency first (BUG-68).

## 11. nginx SEO + caching (BUG-60, BUG-61, BUG-63, BUG-64, BUG-65)

1. Re-install/adapt `deploy/nginx/appointza.conf` (www→apex already present; gzip + `/assets/` immutable; `/lovable-uploads/` → `/images/appointza-logo.png`; robots/sitemap locations).
2. `sudo nginx -t && sudo systemctl reload nginx`
3. Confirm:
   - `curl -sI https://www.appointza.com/` → `301` to apex
   - `curl -sI https://appointza.com/assets/…` → `Cache-Control: … immutable` (when fingerprinted assets are hit)
   - `curl -s https://appointza.com/robots.txt` contains absolute `Sitemap: https://appointza.com/sitemap.xml`
   - `curl -sI https://appointza.com/lovable-uploads/6205c671-a6b9-4927-8268-bd1fa436cd0b.png` → `301` to `/images/appointza-logo.png`
4. **Brotli:** leave `brotli on;` commented unless `ngx_brotli` is installed.
5. **Prerender + apex 404 (BUG-60/62):**
   - UI `npm run build` runs `scripts/prerender-marketing.mjs` after Vite — writes `wwwroot/{route}/index.html` with unique title/description/canonical/OG for `/`, `/plans`, `/features`, etc. Manifest: `wwwroot/marketing-prerender-routes.json`.
   - Kestrel `MarketingHtmlMiddleware` serves those shells; on **appointza.com / www only** returns `404.html` with **HTTP 404** for unknown non-asset paths. **Org subdomains** (`*.appointza.com`, `*.localhost`) and **custom domains** still fall through to SPA `index.html` (do not enable nginx `try_files =404` on the main `location /` proxy).
   - Smoke tests after deploy:
     - `curl -sI https://appointza.com/plans | head` → `200`, HTML contains `Plans & pricing`
     - `curl -sI https://appointza.com/not-a-real-marketing-page | head` → `404`
     - `curl -sI https://yourorg.appointza.com/not-a-real-path | head` → `200` (SPA shell for client router)
   - nginx stays **proxy-only** for apex `location /` — no static `root` + `error_page 404 /404.html` unless you split apex static hosting from org hosts (advanced).

## 12. SEO content (BUG-61, BUG-62)

- Vite copies `public/robots.txt`, `public/sitemap.xml`, `public/404.html`, `public/images/appointza-logo.png` into wwwroot.
- App shells set `noindex` via `Seo`. Marketing pages use `Seo` with canonicals.
- `index.html` default title is neutral (`Appointza`); meta keywords removed.

## 13. Perf measurement (BUG-68, BUG-69)

- React Query already uses `staleTime: 30000`.
- WhatsApp Profile tab: `OrganisationCommunicationIntegration/Select` cached 45s server-side; FE 25s timeout + skeleton.
- Rooms: `OrganisationRoom/Select` supports `skip`/`take`; hospitality UI paginates room definitions.
- Customers: `SelectUniqueClients` with `include_list_stats` batches visit counts; list uses pagination (`CLIENT_PAGE_SIZE` 80).
- After deploy, capture: CRM leads load time, WhatsApp inbox list + messages P95, template sync duration, Meta Graph call latency.
- Apply SQL indexes only if EXPLAIN shows sequential scans on large tables (`idx_room_bookings_customers_performance.sql` when reviewed).

## P4/P5 checklist

- [ ] UI + API build deployed
- [ ] nginx conf reloaded; www→apex, gzip, assets cache, lovable 301
- [ ] `/robots.txt` + `/sitemap.xml` publicly reachable
- [ ] Optional SQL migrations reviewed (not auto-run)
- [ ] Spot-check CRM menu gates + WhatsApp inbox timeout/retry
- [ ] Email campaign audience “Customers with email” smoke-tested
- [ ] Soft-404 strategy accepted or scheduled (prerender / static try_files)

## Round 3 — BUG-68, BUG-17, BUG-19, BUG-06 server steps

### BUG-68 (perf / nginx / indexes)

1. Deploy updated `deploy/nginx/appointza.conf` (adds `text/javascript` + `application/manifest+json` to `gzip_types`; keep `/assets/` immutable cache).
2. `sudo nginx -t && sudo systemctl reload nginx`.
3. Confirm asset responses: `curl -sI -H 'Accept-Encoding: gzip' https://appointza.com/assets/index-*.js | grep -i content-encoding` → `gzip` (or br).
4. After API deploy, spot-check `Server-Timing: app;dur=…` on any `/api/...` response; watch API logs for `Slow API` warnings (>1000 ms).
5. Review then optionally apply `appointza/appointza/Database/migrations/idx_dashboard_performance.sql` (do not auto-run). Bootstrap may already create the same indexes.

### BUG-17 (booking references)

1. Review then apply `appointza/appointza/Database/migrations/booking_reference_registry.sql` (or rely on `HospitalitySchemaBootstrap` after API restart).
2. Run read-only audit: `appointza/appointza/Database/audit/audit_booking_references.sql` (SELECT only) for `BK-261118-1981` / `BK-261118-3709`, blanks, duplicates, orphan status-event refs.
3. Super-admin UI: Organisations → “Find booking by reference”, or `POST /api/SuperAdmin/FindBookingByReference` with `{ "item": { "reference": "BK-…" } }`.

### BUG-19 (SSL — urgent)

1. Follow `deploy/ssl/README-ssl.md` today (renewal window opens ~12 Dec 2026; cert expires 11 Jan 2027).
2. Verify: `sudo certbot certificates`, `systemctl list-timers | grep -i certbot`, `sudo certbot renew --dry-run`.
3. Install `appointza-certbot-renew.timer` (or cron) + optional expiry-check timer; confirm `/var/log/appointza-cert-renew.log`.
4. Wildcard needs DNS-01 — confirm renewal conf authenticator before relying on HTTP-01 paths.

### BUG-06 (Google / Firebase key restrictions)

1. Follow click-by-click steps in `deploy/google-keys-checklist.md` (never paste key values into tickets/git).
2. Restrict browser Maps + Firebase keys by HTTP referrer; server Maps/Routes by IP; Android by package+SHA-1.
3. Confirm `ApplicationSettings:firebase:server_key` is an FCM legacy/`AAAA…` secret (or migrate to HTTP v1) — not the VAPID public key from `config.js`.
4. Browser Maps/VAPID can be edited in server-side `public/config.js` after deploy without a UI rebuild.
5. Wait ~5 minutes after Console changes; verify foreign-referrer Maps fails and server geocoding still works.

Follow-up (commit 6f8019a): booking reference reservation is savepoint-protected and checks existing stays, so no extra server step. The registry table is created by HospitalitySchemaBootstrap on the first hospitality request after deploy.
