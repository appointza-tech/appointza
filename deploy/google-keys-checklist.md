# BUG-06 — Restrict Google Maps, Firebase web, and VAPID keys

**Never paste key values into tickets, git, chat, or this file.** Identify each key by **location / type** only. Restrictions can take up to **~5 minutes** to apply.

## Key inventory (by location — values not listed)

| Label | Where it lives | Typical use |
|-------|----------------|-------------|
| **Maps browser key** | `appointza-ui-canvas/public/config.js` → `googleMapsApiKey` (runtime; editable on server after deploy). Also mirrored in Capacitor Android assets / appointzaadmin AndroidManifest + iOS Info.plist | Maps JavaScript / Places in the browser |
| **Maps server key** | Server `appsettings` (gitignored): `ApplicationSettings:GoogleMapsApiKey`, `ApplicationSettings:Napz:GoogleMapsApiKey`, or env `GoogleMapsApiKey` / `GOOGLE_MAPS_API_KEY`. Read by `GoogleGeocodingService`, `CrmLeadDiscoveryService`, `NapzGoogleProxyService` | Geocoding / Places from the API host |
| **Routes server key** | `ApplicationSettings:Napz:GoogleRoutesApiKey` (or `GOOGLE_ROUTES_API_KEY`) | Google Routes API via Napz proxy |
| **Firebase web API key** | `appointza-ui-canvas/src/config/firebase.config.ts` (overridable via `VITE_FIREBASE_API_KEY` / `APP_CONFIG.firebaseApiKey`); also `public/firebase-messaging-sw.js`; `appsettings` `firebase.web_config.apiKey` | Firebase JS SDK / messaging |
| **Firebase Android key** | `appointza-ui-canvas/android/app/google-services.json`, `appointzaadmin/android/app/google-services.json`, `appsettings` `firebase.android_config.api_key` | Android Firebase SDK |
| **VAPID public key** | `appointza-ui-canvas/public/config.js` → `vapidKey` (also `VITE_VAPID_PUBLIC_KEY`) | Web Push subscription |
| **`firebase.server_key`** | `appsettings` → `ApplicationSettings:firebase:server_key` | Used by `FirebaseNotificationService` as the **FCM Legacy Server Key** (`Authorization: key=…` to `fcm.googleapis.com/fcm/send`). Code expects a key that starts with `AAAA…`. If this setting currently holds the **same value as the browser VAPID public key**, push sends will fail validation — treat it as a **separate secret** (FCM server / service-account path), not the VAPID public key. |

Code change already landed: `GoogleGeocodingService` no longer has a hard-coded Maps key fallback; missing config → skip geocoding with a warning (callers are not crashed).

`config.js` is a **runtime** file: after deploy you can edit Maps / VAPID values on the server without a frontend rebuild.

---

## A. Google Cloud Console — Maps / Routes keys

Firebase project id for related Google APIs: **`appointza-a0d00`**. Maps keys may live in the same or a linked Google Cloud project — pick the project that owns each credential.

1. Open [Google Cloud Console](https://console.cloud.google.com/) → select the correct project.
2. **APIs & Services → Credentials**.
3. Identify each key by creation date / name / last used — match them to the locations above (browser vs server vs Routes). Do not copy values into notes.

### A1. Maps **browser** key (from `config.js`)

**Application restrictions → HTTP referrers**

Add (adjust if you use extra preview hosts):

- `https://appointza.com/*`
- `https://*.appointza.com/*`
- `https://www.appointza.com/*`
- `http://localhost:*/*`
- `http://127.0.0.1:*/*`
- `https://localhost:*/*`

**API restrictions → Restrict key**

- Maps JavaScript API
- Places API (and Places API (New) if the UI uses it)

**Important:** A browser key restricted by HTTP referrer **cannot** be used by the server. Keep a **separate** server Maps key.

### A2. Maps **server** key (appsettings / env)

**Application restrictions → IP addresses**

- Add the public IPv4/IPv6 of the Appointza API host(s) only.

**API restrictions → Restrict key**

- Geocoding API
- Places API / Places API (New) as used by CRM discovery / Napz proxy

### A3. Routes **server** key (`Napz:GoogleRoutesApiKey`)

**Application restrictions → IP addresses** (same API hosts as A2).

**API restrictions → Restrict key**

- Routes API (and any sibling APIs your Napz proxy actually calls)

### A4. Android Maps (if a separate Android-restricted key is used)

**Application restrictions → Android apps**

- Package name from the app’s `applicationId` / `google-services.json`
- SHA-1 of the upload / Play App Signing cert (Play Console → App integrity, or `keytool` for the local debug keystore)

---

## B. Firebase Console — web / Android keys

1. Open [Firebase Console](https://console.firebase.google.com/) → project **`appointza-a0d00`**.
2. **Project settings → General** — Web / Android apps.
3. **Project settings → Cloud Messaging** — Web Push certificates (**VAPID** public key) and (if still enabled) Cloud Messaging API (Legacy) **server key** (`AAAA…`) for `firebase.server_key`.

### B1. Firebase **web** API key (browser)

In Google Cloud **APIs & Services → Credentials**, find the Browser key tied to the Firebase web app:

**Application restrictions → HTTP referrers** — same host list as A1.

**API restrictions** (enable only what the app uses), commonly:

- Firebase Installations API
- FCM Registration API
- Firebase Cloud Messaging API
- Identity Toolkit API (if Firebase Auth is used)
- Token Service API (as required by your Auth flow)

### B2. Firebase **Android** key / app restriction

- Firebase Console → Project settings → Your Android app → add **SHA-1 / SHA-256** fingerprints (debug + Play App Signing).
- In Google Cloud Credentials, restrict the Android key to the package name + SHA-1.

### B3. VAPID public key

- Public by design for Web Push; still only ship it via `config.js` / env, not in random docs.
- Restrict abuse indirectly via Firebase app / domain settings and by keeping FCM **server** credentials private (`firebase.server_key` / service account — never in `config.js`).

---

## C. Billing budget alert

1. Google Cloud Console → **Billing → Budgets & alerts**.
2. Create a monthly budget for the Maps / Firebase project with alerts at 50% / 90% / 100%.

---

## D. If a key was previously unrestricted — rotation

1. Create a **new** restricted key (A1/A2/A3 as appropriate).
2. Put the new value only in the correct place (`config.js` on server for browser; appsettings/env for server — **never commit**).
3. Deploy / reload API and confirm Maps + geocoding + push still work.
4. Disable / delete the old unrestricted key after the cutover window (~5–30 minutes).

---

## E. Verify

1. **Browser Maps from a foreign referrer** (e.g. open DevTools on an unrelated origin and call Maps JS with the browser key, or temporarily host a page on another domain): request should fail (`RefererNotAllowedMapError` / REQUEST_DENIED).
2. **Server geocoding** from the API host with the **IP-restricted** server key still succeeds (create/update a location that triggers geocode, or hit the internal geocoding endpoint as an authenticated operator).
3. Wait up to **~5 minutes** after changing restrictions before treating a failure as permanent.
4. Confirm `firebase.server_key` is an FCM legacy/`AAAA…` secret (or migrate to HTTP v1 service account) — **not** the VAPID public key from `config.js`.
