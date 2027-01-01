import { isStaffUser } from "@/utils/userType.util";
export const CLARITY_PROJECT_ID = "100rk697xsz";

interface ClarityFunction {
  (...args: unknown[]): unknown;
  q?: IArguments[];
  v?: string;
}

declare global {
  interface Window {
    clarity?: ClarityFunction;
  }
}

export interface ClarityIds {
  org_id?: unknown;
  location_id?: unknown;
}

export const CLARITY_FAILURE_EVENTS: ReadonlySet<string> = new Set([
  "signup_failed",
  "otp_failed",
  "booking_failed",
  "payment_failed",
  "no_slots_available",
  "api_error",
  "js_error",
]);

const EXCLUDED = ["/super-admin", "/admin", "/staff"];
const ALLOWED = [
  "/plans",
  "/pricing",
  "/about",
  "/demo",
  "/use-cases",
  "/features",
  "/contact",
  "/help",
  "/blog",
  "/terms",
  "/privacy",
  "/delete-account",
  "/deleteaccount",
  "/explore",
  "/explore-services",
  "/events",
  "/services",
  "/organisations",
  "/turf",
  "/template",
  "/org/template",
  "/public/organization",
  "/public/org",
  "/book-appointment",
  "/book",
  "/user",
  "/register",
  "/login",
  "/otp",
  "/organization",
];
const ALLOWED_AREAS = new Set([
  "marketing",
  "public_site",
  "booking",
  "customer",
  "auth",
  "organization",
]);

function matches(path: string, prefix: string): boolean {
  return path === prefix || path.startsWith(prefix + "/");
}

function normalize(pathname: string): string {
  let p = (pathname || "/").split(/[?#]/)[0].toLowerCase().trim();
  try {
    p = decodeURIComponent(p);
  } catch {
    return "/admin";
  }
  p = p.replace(/\/+/g, "/");
  if (!p.startsWith("/")) p = "/" + p;
  return p.length > 1 ? p.replace(/\/+$/, "") || "/" : p;
}

function isBusinessSubdomain(hostname: string): boolean {
  const host = (hostname || "").toLowerCase();
  if (host === "localhost" || host === "127.0.0.1") return false;
  if (host === "appointza.com" || host === "www.appointza.com") return false;
  return host.endsWith(".appointza.com") || host.endsWith(".localhost");
}

export function isClarityAllowedRoute(pathname: string, hostname?: string): boolean {
  const p = normalize(pathname);
  // Covers the prefixes themselves and any variant such as /admin-panel.
  if (EXCLUDED.some((prefix) => p.startsWith(prefix))) return false;
  if (p === "/" || ALLOWED.some((prefix) => matches(p, prefix))) return true;
  const host = hostname ?? (typeof window !== "undefined" ? window.location.hostname : "");
  return isBusinessSubdomain(host) && p !== "/dashboard" && p !== "/bookings" && p !== "/customers";
}

/** Only numeric or UUID identifiers are sent. Names, emails and phone-like values are dropped. */
export function safeClarityId(value: unknown): string | null {
  if (typeof value !== "string" && typeof value !== "number") return null;
  const s = String(value).trim();
  if (/^[1-9]\d{0,8}$/.test(s)) return s;
  if (/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(s)) {
    return s.toLowerCase();
  }
  return null;
}

type Classify = (pathname: string, hostname?: string) => string;
let classify: Classify | null = null;
let initialized = false;
let scheduled = false;
let loaded = false;
let active = false;
let currentPath = "/";
let currentHost = "";
let currentArea = "";
let ids: { org_id?: string; location_id?: string } = {};
let sentTags: Record<string, string> = {};
let pendingFailures: string[] = [];
let clarityFn: ClarityFunction | undefined;
let guardingProperty = false;
const cleanups: Array<() => void> = [];

function call(...args: unknown[]): void {
  try {
    window.clarity?.(...args);
  } catch {
    // Analytics must never interrupt the application.
  }
}

function isOrgPath(p: string): boolean {
  return matches(p, "/organization") || (p.startsWith("/register/") && p !== "/register/");
}

function storedOrgIds(): { org_id?: string; location_id?: string } {
  try {
    if (!window.localStorage.getItem("auth_token")) return {};
    const raw = window.localStorage.getItem("user_context");
    if (!raw) return {};
    const ctx = JSON.parse(raw) as Record<string, unknown>;
    const org = safeClarityId(ctx?.organisationid);
    const loc =
      safeClarityId(window.localStorage.getItem("organizationlocationid")) ||
      safeClarityId(ctx?.organisationlocationid);
    if (!org && !loc) return {};
    if (!org && !isStaffUser(ctx as { organisationid?: number; organisationlocationid?: number; locationid?: number; isStaff?: boolean })) return {};
    return {
      ...(org ? { org_id: org } : {}),
      ...(loc ? { location_id: loc } : {}),
    };
  } catch {
    return {};
  }
}

function routeIds(p: string): { org_id?: string; location_id?: string } {
  if (isOrgPath(p)) return storedOrgIds();
  const patterns = [
    /^\/book-appointment\/([^/]+)(?:\/([^/]+))?$/,
    /^\/explore\/organization\/([^/]+)$/,
    /^\/public\/organization\/([^/]+)$/,
    /^\/public\/org\/([^/]+)$/,
    /^\/org\/template\/([^/]+)\/[^/]+$/,
  ];
  for (const pattern of patterns) {
    const m = pattern.exec(p);
    if (m) {
      const org = safeClarityId(m[1]);
      const loc = safeClarityId(m[2]);
      return {
        ...(org ? { org_id: org } : {}),
        ...(loc ? { location_id: loc } : {}),
      };
    }
  }
  return {};
}

function sendTags(force = false): void {
  if (!loaded || !active) return;
  if (force) sentTags = {};
  const tags: Record<string, string | undefined> = {
    page_area: currentArea,
    org_id: ids.org_id,
    location_id: ids.location_id,
  };
  for (const [key, value] of Object.entries(tags)) {
    if (!value || sentTags[key] === value) continue;
    if (key === "page_area" && !ALLOWED_AREAS.has(value)) continue;
    call("set", key, value);
    sentTags[key] = value;
  }
}

function areaFor(path: string, host: string): string {
  if (matches(path, "/organization")) return "organization";
  const area = classify ? classify(path, host) : "marketing";
  if (area === "marketing" && isBusinessSubdomain(host)) return "public_site";
  return area;
}

function stopRecording(): void {
  if (loaded && active) {
    active = false;
    call("stop");
  }
  sentTags = {};
  pendingFailures = [];
}

function startOrLoad(): void {
  if (loaded) {
    if (!active) {
      active = true;
      // Drop a stop that Clarity has not processed yet (initial load or SPA restart),
      // otherwise it would run after this restart and stop the allowed page.
      const c = window.clarity;
      if (c && Array.isArray(c.q)) {
        c.q = c.q.filter((entry) => entry[0] !== "stop");
      }
      call("start");
      sendTags(true);
    }
    return;
  }
  scheduleLoad();
}

function loadClarity(): void {
  scheduled = false;
  if (loaded) return;
  const p = normalize(window.location.pathname || currentPath);
  if (!isClarityAllowedRoute(p, window.location.hostname || currentHost)) return;

  try {
    if (!window.clarity) {
      const queue: ClarityFunction = function () {
        // Clarity expects the standard queue of Arguments objects.
        // eslint-disable-next-line prefer-rest-params
        (queue.q = queue.q || []).push(arguments);
      };
      clarityFn = queue;
      window.clarity = queue;
    }
    installReplacementWatcher();
    installNavigationGuard();

    const script = document.createElement("script");
    script.async = true;
    script.src = "https://www.clarity.ms/tag/" + encodeURIComponent(CLARITY_PROJECT_ID);
    script.setAttribute("data-appointza-clarity", "1");
    document.head.appendChild(script);
    loaded = true;
    active = true;
    sendTags(true);
    const failures = pendingFailures;
    pendingFailures = [];
    for (const name of failures) sendFailure(name);
  } catch {
    // Ignore ad blockers and browser restrictions.
  }
}

function scheduleLoad(): void {
  if (scheduled || loaded) return;
  scheduled = true;
  const w = window as Window & {
    requestIdleCallback?: (cb: () => void, options?: { timeout: number }) => number;
  };
  const later = () => {
    const home = normalize(window.location.pathname || "/") === "/";
    if (typeof w.requestIdleCallback === "function") {
      w.requestIdleCallback(loadClarity, { timeout: home ? 8000 : 3000 });
    } else {
      w.setTimeout(loadClarity, home ? 4000 : 1);
    }
  };
  if (document.readyState === "complete") {
    later();
  } else {
    const onLoad = () => later();
    window.addEventListener("load", onLoad, { once: true });
    cleanups.push(() => window.removeEventListener("load", onLoad));
  }
}

/**
 * Clarity restarts itself shortly after every SPA navigation. Keep it stopped on
 * excluded routes and restore the current tags when it starts a new recording.
 */
function reconcileAfterReplacement(): void {
  if (!loaded) return;
  const fn = window.clarity;
  if (!fn || !fn.v) return;
  const actual = normalize(window.location.pathname || currentPath);
  if (!active || !isClarityAllowedRoute(actual, window.location.hostname || currentHost)) {
    active = false;
    sentTags = {};
    call("stop");
    return;
  }
  sendTags(true);
}

function installReplacementWatcher(): void {
  if (guardingProperty) return;
  try {
    const descriptor = Object.getOwnPropertyDescriptor(window, "clarity");
    if (descriptor && !descriptor.configurable) return;
    clarityFn = window.clarity;
    Object.defineProperty(window, "clarity", {
      configurable: true,
      enumerable: true,
      get: () => clarityFn,
      set: (next: ClarityFunction | undefined) => {
        clarityFn = next;
        if (next && typeof next === "function" && loaded) {
          queueMicrotask(() => {
            if (window.clarity === next && next.v) reconcileAfterReplacement();
          });
        }
      },
    });
    guardingProperty = true;
  } catch {
    // Route-based start/stop still applies.
  }
}

function installNavigationGuard(): void {
  const check = () => {
    if (!loaded || !active) return;
    const p = normalize(window.location.pathname || "/");
    if (!isClarityAllowedRoute(p, window.location.hostname || "")) {
      stopRecording();
    }
  };
  for (const method of ["pushState", "replaceState"] as const) {
    const original = window.history[method];
    const wrapped: History[typeof method] = function (this: History, ...args: Parameters<History["pushState"]>) {
      const result = original.apply(this, args);
      check();
      return result;
    };
    try {
      window.history[method] = wrapped;
      cleanups.push(() => {
        if (window.history[method] === wrapped) window.history[method] = original;
      });
    } catch {
      // Ignore if history cannot be wrapped.
    }
  }
  window.addEventListener("popstate", check);
  cleanups.push(() => window.removeEventListener("popstate", check));

  const locationChanged = () => {
    if (isOrgPath(currentPath)) {
      const stored = storedOrgIds();
      setClarityIds(stored);
    }
  };
  window.addEventListener("organizationlocationidChanged", locationChanged);
  cleanups.push(() => window.removeEventListener("organizationlocationidChanged", locationChanged));
}

export function syncClarityRoute(pathname: string, hostname: string | undefined, classifier: Classify): void {
  if (typeof window === "undefined" || typeof document === "undefined") return;
  const capacitor = (window as Window & { Capacitor?: { isNativePlatform?: () => boolean } }).Capacitor;
  if (capacitor?.isNativePlatform?.()) return;

  classify = classifier;
  const p = normalize(pathname);
  const host = hostname ?? window.location.hostname ?? "";
  const changed = !initialized || p !== currentPath || host !== currentHost;
  initialized = true;
  currentPath = p;
  currentHost = host;

  if (!isClarityAllowedRoute(p, host)) {
    ids = {};
    stopRecording();
    return;
  }

  currentArea = areaFor(p, host);
  if (changed) ids = routeIds(p);
  else {
    const routed = routeIds(p);
    ids = { ...ids, ...routed };
  }

  if (changed && loaded && active) sentTags = {};
  startOrLoad();
  sendTags();
}

export function setClarityIds(next: ClarityIds): void {
  if (typeof window === "undefined" || !initialized) return;
  if (!isClarityAllowedRoute(currentPath, currentHost)) return;

  const org = safeClarityId(next.org_id);
  const loc = safeClarityId(next.location_id);
  if (org && ids.org_id && org !== ids.org_id) {
    ids = { org_id: org };
  } else if (org) {
    ids = { ...ids, org_id: org };
  }
  if (loc) ids = { ...ids, location_id: loc };
  sendTags();
}

function sendFailure(name: string): void {
  call("event", name);
  call("upgrade", name);
}

export function trackClarityFailure(name: string, context?: ClarityIds): void {
  if (typeof window === "undefined" || !initialized) return;
  if (!CLARITY_FAILURE_EVENTS.has(name)) return;
  const actual = normalize(window.location.pathname || currentPath);
  if (
    !isClarityAllowedRoute(currentPath, currentHost) ||
    !isClarityAllowedRoute(actual, window.location.hostname || currentHost)
  ) {
    return;
  }
  if (context) setClarityIds(context);
  if (!loaded) {
    if (pendingFailures.length < 20) pendingFailures.push(name);
    return;
  }
  if (active) sendFailure(name);
}

export function __resetClarityForTest(): void {
  while (cleanups.length) cleanups.pop()?.();
  initialized = false;
  scheduled = false;
  loaded = false;
  active = false;
  currentPath = "/";
  currentHost = "";
  currentArea = "";
  ids = {};
  sentTags = {};
  pendingFailures = [];
  if (typeof window !== "undefined") {
    delete window.clarity;
  }
  clarityFn = undefined;
  guardingProperty = false;
  if (typeof document !== "undefined") {
    document.querySelectorAll("script[data-appointza-clarity]").forEach((el) => el.remove());
  }
}
