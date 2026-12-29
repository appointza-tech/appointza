export const GA4_MEASUREMENT_ID = "G-5ZDVW9ZXN9";
export const GTM_CONTAINER_ID = "GTM-WN5T5SND";

export type PageArea = "marketing" | "public_site" | "booking" | "customer" | "auth";
export type BookingType = "appointment" | "room" | "event";

export type AnalyticsPrimitive = string | number | boolean;
export type AnalyticsParams = Record<string, AnalyticsPrimitive | null | undefined>;

export interface AnalyticsContext {
  org_id?: number | string | null;
  location_id?: number | string | null;
  booking_type?: BookingType | null;
}

export type AnalyticsEventName =
  // Sign-up & onboarding
  | "signup_view"
  | "signup_start"
  | "otp_requested"
  | "otp_failed"
  | "otp_verified"
  | "google_signin_click"
  | "signup_failed"
  | "sign_up"
  | "business_profile_completed"
  | "onboarding_failed"
  // Login
  | "login"
  | "login_failed"
  // Public business site
  | "site_view"
  | "cta_click"
  | "contact_form_submit"
  | "contact_form_failed"
  // Appointment booking
  | "booking_start"
  | "service_selected"
  | "slot_viewed"
  | "no_slots_available"
  | "slot_selected"
  | "details_submitted"
  | "booking_auth_required"
  | "payment_start"
  | "payment_success"
  | "payment_failed"
  | "payment_cancelled"
  | "booking_completed"
  | "booking_failed"
  // Room booking
  | "room_view"
  | "room_dates_selected"
  | "room_unavailable"
  // Events
  | "event_view"
  | "event_register_start"
  | "event_full"
  // Customer side
  | "explore_search"
  | "business_click"
  | "booking_cancelled"
  | "booking_rescheduled"
  // Errors
  | "api_error"
  | "js_error";

declare global {
  interface Window {
    dataLayer?: unknown[];
    gtag?: (...args: unknown[]) => void;
    __APPOINTZA_GTM_LOADED__?: boolean;
    [key: `ga-disable-${string}`]: boolean | undefined;
  }
}

const MAX_EVENT_NAME_LEN = 40;
const MAX_PARAM_VALUE_LEN = 100;

const ADMIN_ROUTE_PREFIXES = ["/organization", "/super-admin", "/admin", "/staff"];

const PII_KEY_PATTERN =
  /(^|_)(email|mail|phone|mobile|tel|whatsapp|name|fullname|username|first_name|last_name|customer_name|guest_name|user_name|otp|code_otp|token|jwt|auth|authorization|password|passcode|secret|address|street|pincode|zip|gst|pan|card|cvv|cookie|ip|ip_address|ssn|aadhaar)($|_)/i;

const EMAIL_VALUE_PATTERN = /\b[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}\b/;
const PHONE_VALUE_PATTERN = /(?:\+?\d[\d\s().-]{8,}\d)/;
const JWT_VALUE_PATTERN = /\beyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\b/;

let activeContext: AnalyticsContext = {};

// API error throttling state
const API_ERROR_DEDUP_MS = 30_000;
const API_ERROR_WINDOW_MS = 60_000;
const API_ERROR_MAX_PER_WINDOW = 10;
const apiErrorLastSent = new Map<string, number>();
let apiErrorWindowTimestamps: number[] = [];

export function isAdminRoute(pathname: string): boolean {
  const normalized = (pathname || "/").toLowerCase().trim();
  return ADMIN_ROUTE_PREFIXES.some(
    (prefix) => normalized === prefix || normalized.startsWith(`${prefix}/`),
  );
}

function isBusinessSubdomainHost(hostname: string): boolean {
  const host = (hostname || "").toLowerCase().trim();
  if (!host || host === "localhost" || host === "127.0.0.1") return false;
  if (host === "appointza.com" || host === "www.appointza.com") return false;
  return host.endsWith(".appointza.com") || host.endsWith(".localhost");
}

export function getPageArea(pathname: string, hostname?: string): PageArea {
  const p = (pathname || "/").toLowerCase();
  const host =
    hostname ?? (typeof window !== "undefined" ? window.location.hostname : "");

  if (
    p.startsWith("/book-appointment") ||
    p === "/book" ||
    p.startsWith("/book/") ||
    /^\/user\/events\/[^/]+\/book(\/|$)/.test(p)
  ) {
    return "booking";
  }

  if (
    p === "/login" ||
    p.startsWith("/login/") ||
    p === "/register" ||
    p.startsWith("/register/") ||
    p === "/otp" ||
    p.startsWith("/otp/")
  ) {
    return "auth";
  }

  if (
    p.startsWith("/template/") ||
    p.startsWith("/org/template/") ||
    p.startsWith("/public/organization/") ||
    p.startsWith("/explore/organization/") ||
    (isBusinessSubdomainHost(host) && (p === "/" || p === ""))
  ) {
    return "public_site";
  }

  if (
    p === "/explore" ||
    p.startsWith("/explore/") ||
    p === "/explore-services" ||
    p.startsWith("/user/") ||
    p === "/user" ||
    p === "/events" ||
    p.startsWith("/events/") ||
    p === "/services" ||
    p.startsWith("/services/") ||
    p === "/organisations" ||
    p.startsWith("/organisations/") ||
    p === "/turf" ||
    p.startsWith("/turf/")
  ) {
    return "customer";
  }

  return "marketing";
}

export function sanitizeEventName(name: string): string {
  const cleaned = String(name || "")
    .trim()
    .toLowerCase()
    .replace(/[^a-z0-9_]+/g, "_")
    .replace(/^_+|_+$/g, "");
  if (!cleaned) return "";
  const withPrefix = /^[a-z]/.test(cleaned) ? cleaned : `e_${cleaned}`;
  return withPrefix.slice(0, MAX_EVENT_NAME_LEN);
}

export function containsPiiValue(value: string): boolean {
  if (!value) return false;
  return (
    EMAIL_VALUE_PATTERN.test(value) ||
    PHONE_VALUE_PATTERN.test(value) ||
    JWT_VALUE_PATTERN.test(value)
  );
}

export function scrubPiiText(raw: string, maxLen = MAX_PARAM_VALUE_LEN): string {
  const text = String(raw || "")
    .replace(JWT_VALUE_PATTERN, "[redacted]")
    .replace(EMAIL_VALUE_PATTERN, "[redacted]")
    .replace(PHONE_VALUE_PATTERN, "[redacted]")
    .replace(/\s+/g, " ")
    .trim();
  return text.slice(0, maxLen);
}

export function sanitizeParams(
  params?: AnalyticsParams,
): Record<string, AnalyticsPrimitive> {
  const out: Record<string, AnalyticsPrimitive> = {};
  if (!params) return out;

  for (const [rawKey, rawVal] of Object.entries(params)) {
    if (rawVal === null || rawVal === undefined) continue;
    const key = rawKey
      .trim()
      .toLowerCase()
      .replace(/[^a-z0-9_]+/g, "_")
      .replace(/^_+|_+$/g, "")
      .slice(0, MAX_EVENT_NAME_LEN);
    if (!key) continue;
    if (PII_KEY_PATTERN.test(key)) continue;

    if (typeof rawVal === "boolean") {
      out[key] = rawVal;
    } else if (typeof rawVal === "number") {
      if (Number.isFinite(rawVal)) {
        out[key] = rawVal;
      }
    } else if (typeof rawVal === "string") {
      const scrubbed = scrubPiiText(rawVal, MAX_PARAM_VALUE_LEN);
      if (scrubbed) {
        out[key] = scrubbed;
      }
    }
  }
  return out;
}

export function sanitizeEndpointPath(url: string): string {
  if (!url) return "/";
  let path = url;
  try {
    const parsed = new URL(url, "https://appointza.com");
    path = parsed.pathname || "/";
  } catch {
    path = url.split("?")[0].split("#")[0] || "/";
  }
  const normalized = path
    .split("/")
    .map((seg) => {
      if (!seg) return "";
      if (/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(seg)) {
        return ":uuid";
      }
      if (/^\d+$/.test(seg)) {
        return ":id";
      }
      if (containsPiiValue(seg)) {
        return ":redacted";
      }
      return seg;
    })
    .join("/");
  return (normalized.startsWith("/") ? normalized : `/${normalized}`).slice(
    0,
    MAX_PARAM_VALUE_LEN,
  );
}

export function extractErrorReason(error: unknown, fallback = "unknown_error"): string {
  if (!error) return fallback;
  const errObj = error as {
    code?: string;
    message?: string;
    response?: { status?: number; data?: { code?: string; error?: string; message?: string } };
  };
  const candidate =
    errObj?.response?.data?.code ||
    errObj?.response?.data?.error ||
    errObj?.response?.data?.message ||
    errObj?.code ||
    errObj?.message ||
    (typeof error === "string" ? error : "");
  const cleaned = scrubPiiText(String(candidate || ""), MAX_PARAM_VALUE_LEN);
  if (cleaned) return cleaned;
  if (errObj?.response?.status) return `http_${errObj.response.status}`;
  return fallback;
}

export function setAnalyticsContext(ctx: AnalyticsContext): void {
  activeContext = { ...activeContext, ...ctx };
}

export function clearAnalyticsContext(): void {
  activeContext = {};
}

export function ensureGtag(): ((...args: unknown[]) => void) | null {
  if (typeof window === "undefined") return null;
  window.dataLayer = window.dataLayer || [];
  if (typeof window.gtag !== "function") {
    window.gtag = function gtag() {
      // eslint-disable-next-line prefer-rest-params
      window.dataLayer?.push(arguments);
    };
  }
  return window.gtag;
}

function injectGtmIfNeeded(): void {
  if (typeof window === "undefined" || typeof document === "undefined") return;
  if (window.__APPOINTZA_GTM_LOADED__) return;
  if (
    document.querySelector(
      `script[src*="googletagmanager.com/gtm.js?id=${GTM_CONTAINER_ID}"]`,
    )
  ) {
    window.__APPOINTZA_GTM_LOADED__ = true;
    return;
  }
  window.__APPOINTZA_GTM_LOADED__ = true;
  window.dataLayer = window.dataLayer || [];
  window.dataLayer.push({ "gtm.start": Date.now(), event: "gtm.js" });
  const script = document.createElement("script");
  script.async = true;
  script.src = `https://www.googletagmanager.com/gtm.js?id=${GTM_CONTAINER_ID}`;
  document.head.appendChild(script);
}

/**
 * Keep GA4 / GTM disabled on admin routes and enabled with page_area on public routes.
 * Does NOT fire a duplicate manual page_view because GTM's GA4 tag (G-5ZDVW9ZXN9)
 * has Enhanced Measurement history-change tracking enabled.
 */
export function syncAnalyticsRoute(pathname: string, hostname?: string): void {
  if (typeof window === "undefined") return;
  const disableKey = `ga-disable-${GA4_MEASUREMENT_ID}` as const;

  if (isAdminRoute(pathname)) {
    window[disableKey] = true;
    clearAnalyticsContext();
    return;
  }

  window[disableKey] = false;
  injectGtmIfNeeded();
  const gtag = ensureGtag();
  if (!gtag) return;

  const pageArea = getPageArea(pathname, hostname);
  if (pageArea !== "public_site" && pageArea !== "booking") {
    clearAnalyticsContext();
  }
  gtag("set", { page_area: pageArea });
}

export function track(
  eventName: AnalyticsEventName | string,
  params?: AnalyticsParams,
): boolean {
  if (typeof window === "undefined") return false;
  const pathname = window.location?.pathname || "/";
  if (isAdminRoute(pathname)) return false;

  const safeEventName = sanitizeEventName(eventName);
  if (!safeEventName) return false;

  const gtag = ensureGtag();
  if (!gtag) return false;

  const merged: AnalyticsParams = {
    page_area: getPageArea(pathname, window.location?.hostname),
    ...(activeContext.org_id !== undefined && activeContext.org_id !== null
      ? { org_id: activeContext.org_id }
      : {}),
    ...(activeContext.location_id !== undefined && activeContext.location_id !== null
      ? { location_id: activeContext.location_id }
      : {}),
    ...(activeContext.booking_type ? { booking_type: activeContext.booking_type } : {}),
    ...(params || {}),
  };

  const cleanParams = sanitizeParams(merged);
  gtag("event", safeEventName, cleanParams);
  return true;
}

/**
 * Fires the Google Ads sign-up conversion ONLY when a real sign-up succeeds.
 * Always invokes onDone even if GTM/gtag is blocked by an ad blocker.
 */
export function trackAdsSignUpConversion(
  method: "email" | "google",
  onDone?: () => void,
): void {
  let finished = false;
  const finishOnce = () => {
    if (finished) return;
    finished = true;
    onDone?.();
  };

  if (typeof window === "undefined" || isAdminRoute(window.location?.pathname || "/")) {
    finishOnce();
    return;
  }

  const gtag = ensureGtag();
  if (!gtag) {
    finishOnce();
    return;
  }

  const timer = window.setTimeout(finishOnce, 2100);
  const callback = () => {
    window.clearTimeout(timer);
    finishOnce();
  };

  gtag("event", "ads_conversion_Sign_up_1", {
    method,
    page_area: getPageArea(window.location?.pathname || "/", window.location?.hostname),
    event_callback: callback,
    event_timeout: 2000,
  });
}

export function trackApiError(url: string, status: number, now = Date.now()): boolean {
  if (typeof window === "undefined") return false;
  const pathname = window.location?.pathname || "/";
  if (isAdminRoute(pathname)) return false;
  if (!Number.isFinite(status) || status < 400 || status > 599) return false;

  const endpoint = sanitizeEndpointPath(url);
  const dedupKey = `${endpoint}|${status}`;

  const last = apiErrorLastSent.get(dedupKey);
  if (last !== undefined && now - last < API_ERROR_DEDUP_MS) {
    return false;
  }

  apiErrorWindowTimestamps = apiErrorWindowTimestamps.filter(
    (ts) => now - ts < API_ERROR_WINDOW_MS,
  );
  if (apiErrorWindowTimestamps.length >= API_ERROR_MAX_PER_WINDOW) {
    return false;
  }

  apiErrorLastSent.set(dedupKey, now);
  apiErrorWindowTimestamps.push(now);

  return track("api_error", {
    endpoint,
    status,
    page_area: getPageArea(pathname, window.location?.hostname),
  });
}

export function trackJsError(message: string, route?: string): boolean {
  if (typeof window === "undefined") return false;
  const pathname = route || window.location?.pathname || "/";
  if (isAdminRoute(pathname)) return false;

  return track("js_error", {
    message: scrubPiiText(message || "unknown_js_error", MAX_PARAM_VALUE_LEN),
    route: sanitizeEndpointPath(pathname),
  });
}

export function __resetAnalyticsForTest(): void {
  activeContext = {};
  apiErrorLastSent.clear();
  apiErrorWindowTimestamps = [];
}
