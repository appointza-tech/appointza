import { describe, it, expect, beforeEach, vi } from "vitest";
import {
  GA4_MEASUREMENT_ID,
  __resetAnalyticsForTest,
  extractErrorReason,
  getPageArea,
  isAdminRoute,
  sanitizeEndpointPath,
  sanitizeParams,
  setAnalyticsContext,
  syncAnalyticsRoute,
  track,
  trackAdsSignUpConversion,
  trackApiError,
  trackJsError,
} from "./analytics";

function setWindowPath(pathname: string, hostname = "appointza.com") {
  Object.defineProperty(window, "location", {
    configurable: true,
    value: {
      pathname,
      hostname,
      search: "",
      hash: "",
      href: `https://${hostname}${pathname}`,
    },
  });
}

describe("analytics helper", () => {
  let gtagMock: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    __resetAnalyticsForTest();
    gtagMock = vi.fn();
    window.dataLayer = [];
    window.gtag = gtagMock;
    window.__APPOINTZA_GTM_LOADED__ = true;
    setWindowPath("/");
  });

  it("identifies admin and internal routes", () => {
    expect(isAdminRoute("/organization")).toBe(true);
    expect(isAdminRoute("/organization/dashboard")).toBe(true);
    expect(isAdminRoute("/super-admin")).toBe(true);
    expect(isAdminRoute("/super-admin/users")).toBe(true);
    expect(isAdminRoute("/admin")).toBe(true);
    expect(isAdminRoute("/admin/login")).toBe(true);
    expect(isAdminRoute("/staff/home")).toBe(true);

    expect(isAdminRoute("/")).toBe(false);
    expect(isAdminRoute("/register")).toBe(false);
    expect(isAdminRoute("/template/abc")).toBe(false);
    expect(isAdminRoute("/book-appointment/1")).toBe(false);
    expect(isAdminRoute("/user/dashboard")).toBe(false);
  });

  it("suppresses all tracking on admin routes", () => {
    setWindowPath("/organization/services");
    expect(track("booking_start", { org_id: 12 })).toBe(false);
    expect(trackApiError("/api/Services/Select", 500)).toBe(false);
    expect(trackJsError("Boom")).toBe(false);
    expect(gtagMock).not.toHaveBeenCalled();

    syncAnalyticsRoute("/organization/dashboard");
    expect(window[`ga-disable-${GA4_MEASUREMENT_ID}`]).toBe(true);
  });

  it("re-enables GA4 on public routes and sets page_area", () => {
    syncAnalyticsRoute("/organization/dashboard");
    expect(window[`ga-disable-${GA4_MEASUREMENT_ID}`]).toBe(true);

    syncAnalyticsRoute("/book-appointment/42");
    expect(window[`ga-disable-${GA4_MEASUREMENT_ID}`]).toBe(false);
    expect(gtagMock).toHaveBeenCalledWith("set", { page_area: "booking" });
  });

  it("classifies page_area accurately", () => {
    expect(getPageArea("/", "appointza.com")).toBe("marketing");
    expect(getPageArea("/plans", "appointza.com")).toBe("marketing");
    expect(getPageArea("/", "napz.appointza.com")).toBe("public_site");
    expect(getPageArea("/template/1afeae5a", "appointza.com")).toBe("public_site");
    expect(getPageArea("/book-appointment/10", "appointza.com")).toBe("booking");
    expect(getPageArea("/book", "napz.appointza.com")).toBe("booking");
    expect(getPageArea("/user/events/5/book", "appointza.com")).toBe("booking");
    expect(getPageArea("/register", "appointza.com")).toBe("auth");
    expect(getPageArea("/login", "appointza.com")).toBe("auth");
    expect(getPageArea("/otp", "appointza.com")).toBe("auth");
    expect(getPageArea("/explore", "appointza.com")).toBe("customer");
    expect(getPageArea("/user/appointments", "appointza.com")).toBe("customer");
  });

  it("strips PII keys and scrubs PII values while enforcing GA4 length limits", () => {
    const clean = sanitizeParams({
      email: "user@example.com",
      user_email: "u@e.com",
      phone: "9876543210",
      mobile: "+91 98765 43210",
      full_name: "Aravindan",
      otp: "123456",
      token: "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.abc123456789",
      reason: "Failed for user@example.com and +91 9876543210",
      long_text: "a".repeat(150),
      org_id: 37,
      booking_type: "room",
    });

    expect(clean.email).toBeUndefined();
    expect(clean.user_email).toBeUndefined();
    expect(clean.phone).toBeUndefined();
    expect(clean.mobile).toBeUndefined();
    expect(clean.full_name).toBeUndefined();
    expect(clean.otp).toBeUndefined();
    expect(clean.token).toBeUndefined();

    expect(clean.reason).toBe("Failed for [redacted] and [redacted]");
    expect(String(clean.long_text).length).toBe(100);
    expect(clean.org_id).toBe(37);
    expect(clean.booking_type).toBe("room");
  });

  it("sanitizes endpoint paths by removing query strings, IDs, and UUIDs", () => {
    expect(
      sanitizeEndpointPath(
        "https://appointza.com/api/Appointments/12345/slots/1afeae5a-65a4-413c-8413-94cacb2997dd?phone=9876543210",
      ),
    ).toBe("/api/Appointments/:id/slots/:uuid");
  });

  it("attaches common context params and sends events via gtag", () => {
    setWindowPath("/book-appointment/37");
    setAnalyticsContext({ org_id: 37, location_id: 5, booking_type: "appointment" });
    expect(track("booking_completed", { value: 500, currency: "INR" })).toBe(true);
    expect(gtagMock).toHaveBeenCalledWith("event", "booking_completed", {
      page_area: "booking",
      org_id: 37,
      location_id: 5,
      booking_type: "appointment",
      value: 500,
      currency: "INR",
    });
  });

  it("throttles duplicate api_error events and ignores 2xx/3xx", () => {
    setWindowPath("/explore");
    expect(trackApiError("/api/Public/Explore", 200, 1000)).toBe(false);
    expect(trackApiError("/api/Public/Explore?q=spa", 500, 1000)).toBe(true);
    // Duplicate within 30s suppressed
    expect(trackApiError("/api/Public/Explore?q=salon", 500, 10_000)).toBe(false);
    // After 30s allowed again
    expect(trackApiError("/api/Public/Explore?q=salon", 500, 35_000)).toBe(true);
  });

  it("fires ads_conversion_Sign_up_1 only when trackAdsSignUpConversion is called and invokes callback", () => {
    setWindowPath("/register");
    const onDone = vi.fn();
    gtagMock.mockImplementation((_cmd: string, _name: string, params?: { event_callback?: () => void }) => {
      params?.event_callback?.();
    });

    trackAdsSignUpConversion("email", onDone);
    expect(gtagMock).toHaveBeenCalledWith(
      "event",
      "ads_conversion_Sign_up_1",
      expect.objectContaining({
        method: "email",
        page_area: "auth",
        event_timeout: 2000,
      }),
    );
    expect(onDone).toHaveBeenCalledTimes(1);
  });

  it("extracts scrubbed error reasons", () => {
    expect(
      extractErrorReason({ response: { data: { message: "OTP invalid for test@mail.com" } } }),
    ).toBe("OTP invalid for [redacted]");
  });
});
