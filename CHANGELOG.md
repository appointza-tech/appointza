# Hospitality and Booking Fixes

## Bug 1 — Admin New stay
- **Root cause:** Quote availability depended on a valid room match and the dialog could submit while the quote was stale, pending, or failed.
- **Fix:** Use the room ID consistently for Quote and Create, resolve numeric IDs and room codes on the backend, require a successful current quote before enabling Create, and show quote failures inline. The flow does not invoke OTP/SMS.

## Bug 2 — Checkout details, audit, and timezone
- **Root cause:** Room-level details could fall back to another stay; checkout did not consistently preserve booking-specific audit data; frontend parsing treated timezone-less timestamps as local time.
- **Fix:** Keep details/actions pinned to the selected booking ID, persist checkout time/actor and history events, backfill completed stays, and format stored timestamps through the shared Asia/Kolkata formatter.

## Bug 3 — Garbled currency and separators
- **Root cause:** Appointment UI strings and HTML encoding were not consistently handled as UTF-8.
- **Fix:** Format INR through the shared formatter, declare UTF-8 in the document, and set UTF-8 for HTML responses. Source and current production/Capacitor build outputs were searched for mojibake.

## Bug 4 — Customer dashboard counts
- **Root cause:** Counts must follow the same normalized status buckets as the booking lists, including no-shows.
- **Fix:** Preserve the shared status resolver for Active, Completed, Cancelled, and No-show, and verify that Total is their sum with the requested 2/1/4/4 fixture.

## Bug 5 — Past stays
- **Root cause:** A reserved stay could remain active after checkout day even when it had never been checked in.
- **Fix:** Compute No-show on read as a fallback, persist past no-shows with a scheduled worker, backfill legacy rows, and suppress cancellation copy for past stays.

## Bug 6 — Room validation
- **Root cause:** The editor did not use form validity to control Save availability.
- **Fix:** Disable Save while capacity or price validation fails; retain backend 400 validation.

## Bug 7 — Stay and room-edit UI
- **Root cause:** Stay rows lacked clear separation, latest-stay selection could prefer a newer cancellation, and save feedback/closing was not ordered reliably.
- **Fix:** Render distinct stay rows, select the latest non-cancelled stay, and show success before closing and refreshing the room list.

## Bug 8 — Admin page loading
- **Root cause:** Independent profile data requests were serialized and room/history lookups lacked supporting indexes and loading placeholders.
- **Fix:** Fetch independent profile data in parallel, use skeletons, and add room/history/appointment indexes. The requested sub-2-second production target has not been benchmarked in this environment.

## Bug 9 — Staff lookup privacy
- **Root cause:** OTP-based walk-in lookup was not a suitable path for staff-invite checks.
- **Fix:** Verify direct staff lookup by phone without OTP; responses keep full details for existing organization members and mask outside-organization identities.

## Verification notes
- Unit tests, backend tests, production build, and the Playwright suite passed.
- Database backfill/worker behavior still requires verification against the deployed PostgreSQL database.
- Razorpay key rotation and production deployment are operational steps and were not performed here.
