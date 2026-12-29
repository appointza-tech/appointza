import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  __resetAnalyticsForTest,
  getPageArea,
  setAnalyticsContext,
  syncAnalyticsRoute,
  track,
  trackApiError,
  trackJsError,
} from "./analytics";
import {
  CLARITY_PROJECT_ID,
  __resetClarityForTest,
  isClarityAllowedRoute,
  setClarityIds,
  syncClarityRoute,
} from "./clarity";

function setLocation(path: string, hostname = "appointza.com") {
  Object.defineProperty(window, "location", {
    configurable: true,
    writable: true,
    value: { pathname: path, hostname, search: "", hash: "", href: `https://${hostname}${path}` },
  });
}

function go(path: string, hostname = "appointza.com") {
  setLocation(path, hostname);
  syncClarityRoute(path, undefined, getPageArea);
  syncAnalyticsRoute(path);
}

function scripts() {
  return document.querySelectorAll('script[src*="clarity.ms"]');
}

function calls(): unknown[][] {
  return Array.from(window.clarity?.q ?? []).map((entry) => Array.from(entry));
}

function flush() {
  vi.runOnlyPendingTimers();
}

const originalLocation = Object.getOwnPropertyDescriptor(window, "location");

describe("Microsoft Clarity", () => {
  beforeEach(() => {
    vi.useFakeTimers();
    localStorage.clear();
    __resetClarityForTest();
    __resetAnalyticsForTest();
    window.gtag = vi.fn();
    window.__APPOINTZA_GTM_LOADED__ = true;
    setLocation("/");
  });

  afterEach(() => {
    vi.clearAllTimers();
    vi.useRealTimers();
    __resetClarityForTest();
    __resetAnalyticsForTest();
    localStorage.clear();
    if (originalLocation) Object.defineProperty(window, "location", originalLocation);
  });

  it.each([
    "/",
    "/plans",
    "/explore",
    "/template/abc",
    "/book-appointment/1/2",
    "/book",
    "/user/events/5/book",
    "/user/dashboard",
    "/register",
    "/register/business",
    "/login",
    "/otp",
    "/organization",
    "/organization/services",
    "/organization/hospitality",
    "/organization/profile",
    "/organization/staff",
  ])("allows %s", (path) => {
    expect(isClarityAllowedRoute(path, "appointza.com")).toBe(true);
  });

  it.each([
    "/super-admin",
    "/super-admin/users",
    "/admin",
    "/admin/login",
    "/staff",
    "/staff/home",
    "/SUPER-ADMIN/",
    "//admin/login",
    "/unknown-page",
  ])("does not load on excluded route %s", (path) => {
    go(path);
    flush();
    expect(scripts()).toHaveLength(0);
    if (path !== "/unknown-page") { expect(isClarityAllowedRoute(path, "salon.appointza.com")).toBe(false); }
  });

  it("loads lazily after idle and records business subdomains", () => {
    go("/", "salon.appointza.com");
    expect(scripts()).toHaveLength(0);
    flush();
    expect(scripts()).toHaveLength(1);
    expect((scripts()[0] as HTMLScriptElement).async).toBe(true);
    expect((scripts()[0] as HTMLScriptElement).src).toBe(
      `https://www.clarity.ms/tag/${CLARITY_PROJECT_ID}`,
    );
    expect(calls()).toContainEqual(["set", "page_area", "public_site"]);
  });

  it("waits for window load", () => {
    const descriptor = Object.getOwnPropertyDescriptor(document, "readyState");
    Object.defineProperty(document, "readyState", { configurable: true, value: "loading" });
    try {
      go("/plans");
      flush();
      expect(scripts()).toHaveLength(0);
      Object.defineProperty(document, "readyState", { configurable: true, value: "complete" });
      window.dispatchEvent(new Event("load"));
      expect(scripts()).toHaveLength(0);
      flush();
      expect(scripts()).toHaveLength(1);
    } finally {
      if (descriptor) Object.defineProperty(document, "readyState", descriptor);
      else delete (document as unknown as Record<string, unknown>).readyState;
    }
  });

  it("does not load if the user enters an excluded route before idle", () => {
    go("/");
    go("/super-admin");
    flush();
    expect(scripts()).toHaveLength(0);
    go("/login");
    flush();
    expect(scripts()).toHaveLength(1);
  });

  it("stops on excluded routes and starts again on return without loading twice", () => {
    go("/plans");
    flush();
    const clarity = vi.fn();
    window.clarity = clarity;

    go("/admin");
    expect(clarity).toHaveBeenCalledWith("stop");
    clarity.mockClear();

    track("js_error", { message: "ignored" });
    go("/staff");
    expect(clarity).not.toHaveBeenCalled();

    go("/register");
    expect(clarity).toHaveBeenCalledWith("start");
    expect(clarity).toHaveBeenCalledWith("set", "page_area", "auth");
    expect(scripts()).toHaveLength(1);
  });

  it("stops Clarity again if it restarts itself on an excluded route", async () => {
    go("/");
    flush();
    go("/super-admin");

    const restarted = Object.assign(vi.fn(), { v: "test" });
    window.clarity = restarted;
    await Promise.resolve();
    expect(restarted).toHaveBeenCalledWith("stop");
  });

  it.each([
    "signup_failed",
    "otp_failed",
    "booking_failed",
    "payment_failed",
    "no_slots_available",
  ])("forwards %s and prioritises the recording", (name) => {
    go("/register");
    flush();
    const clarity = vi.fn();
    window.clarity = clarity;
    track(name, { email: "person@example.com", reason: "person@example.com" });
    expect(clarity).toHaveBeenCalledWith("event", name);
    expect(clarity).toHaveBeenCalledWith("upgrade", name);
    expect(JSON.stringify(clarity.mock.calls)).not.toContain("person@example.com");
  });

  it("forwards API and JavaScript errors but not successful funnel events", () => {
    go("/explore");
    flush();
    const clarity = vi.fn();
    window.clarity = clarity;
    trackApiError("/api/Test", 500);
    trackJsError("Boom");
    track("booking_completed", { value: 100 });
    expect(clarity).toHaveBeenCalledWith("event", "api_error");
    expect(clarity).toHaveBeenCalledWith("event", "js_error");
    expect(clarity).not.toHaveBeenCalledWith("event", "booking_completed");
  });

  it("keeps early failures until Clarity loads", () => {
    go("/otp");
    track("otp_failed", { step: "verify" });
    expect(window.clarity).toBeUndefined();
    flush();
    expect(calls()).toContainEqual(["event", "otp_failed"]);
    expect(calls()).toContainEqual(["upgrade", "otp_failed"]);
  });

  it("tags business sites and organisation admin without changing GA4 admin behaviour", () => {
    go("/template/abc");
    setAnalyticsContext({ org_id: 37, location_id: 5 });
    flush();
    expect(calls()).toContainEqual(["set", "org_id", "37"]);
    expect(calls()).toContainEqual(["set", "location_id", "5"]);

    const clarity = vi.fn();
    window.clarity = clarity;
    localStorage.setItem("auth_token", "test-token");
    localStorage.setItem(
      "user_context",
      JSON.stringify({
        organisationid: 26,
        organisationlocationid: 29,
        useremail: "owner@example.com",
        usermobile: "9876543210",
        username: "Owner Name",
      }),
    );
    go("/organization/services");
    expect(clarity).toHaveBeenCalledWith("set", "page_area", "organization");
    expect(clarity).toHaveBeenCalledWith("set", "org_id", "26");
    expect(clarity).toHaveBeenCalledWith("set", "location_id", "29");

    expect(trackApiError("/api/Services/Select", 500)).toBe(false);
    expect(clarity).toHaveBeenCalledWith("event", "api_error");
    expect(window.gtag).not.toHaveBeenCalledWith("event", "api_error", expect.anything());

    const sent = JSON.stringify(clarity.mock.calls);
    expect(sent).not.toContain("owner@example.com");
    expect(sent).not.toContain("9876543210");
    expect(sent).not.toContain("Owner Name");
    expect(sent).not.toContain("test-token");
  });

  it("never sends personal data as tags", () => {
    go("/template/abc");
    flush();
    const clarity = vi.fn();
    window.clarity = clarity;
    const personal = {
      org_id: "person@example.com",
      location_id: "9876543210",
      email: "person@example.com",
      name: "Aravindan",
      phone: "9876543210",
    };
    setClarityIds(personal);
    setAnalyticsContext({ org_id: "Aravindan", location_id: 9876543210 });
    track("booking_failed", personal);
    go("/public/org/person@example.com");

    const tags = clarity.mock.calls.filter((c) => c[0] === "set");
    for (const c of tags) {
      expect(["page_area", "org_id", "location_id"]).toContain(c[1]);
    }
    const sent = JSON.stringify(clarity.mock.calls);
    expect(sent).not.toContain("person@example.com");
    expect(sent).not.toContain("9876543210");
    expect(sent).not.toContain("Aravindan");
    expect(tags.some((c) => c[1] === "org_id" || c[1] === "location_id")).toBe(false);
  });
});
