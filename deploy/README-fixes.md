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

## Quick checklist

- [ ] `ASPNETCORE_ENVIRONMENT=Production`
- [ ] `Swagger:Enabled=false`
- [ ] nginx snippet + site config reloaded; certbot OK
- [ ] Hostile CORS origin refused; good org subdomain allowed
- [ ] `/api/does-not-exist` → JSON 404
- [ ] `/health/ready` → 200 when DB is up
- [ ] Security headers present on HTML and API
- [ ] GCP Maps / Firebase / VAPID restrictions reviewed manually
