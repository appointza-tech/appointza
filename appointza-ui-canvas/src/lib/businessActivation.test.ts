import { beforeEach, describe, expect, it, vi } from "vitest";
import axios from "axios";
import {
  ADS_BUSINESS_ACTIVATED_EVENT,
  BUSINESS_ACTIVATED_EVENT,
  GA4_MEASUREMENT_ID,
  __resetAnalyticsForTest,
  __resetBusinessActivationForTest,
  businessActivationStorageKey,
  maybeTrackBusinessActivatedFromCreate,
  track,
  trackBusinessActivated,
} from "@/lib/analytics";
import { OrganisationServicesService } from "@/services/organisationservices.service";
import { EventService } from "@/services/event.service";
import { HospitalityService } from "@/services/hospitality.service";
import { OrganisationServices } from "@/models/organisationservices.model";
import { Event } from "@/models/event.model";
import { OrganisationRoom } from "@/models/hospitality.model";

const DISABLE_KEY = "ga-disable-" + GA4_MEASUREMENT_ID;

function setWindowPath(pathname: string) {
  Object.defineProperty(window, "location", {
    configurable: true,
    value: { pathname, hostname: "appointza.com", search: "", hash: "", href: "https://appointza.com" + pathname },
  });
}

type Call = unknown[];

describe("business_activated conversion", () => {
  let gtagMock: ReturnType<typeof vi.fn>;

  const eventCalls = (name: string): Call[] =>
    gtagMock.mock.calls.filter((c) => c[0] === "event" && c[1] === name) as Call[];

  beforeEach(() => {
    __resetAnalyticsForTest();
    __resetBusinessActivationForTest();
    vi.restoreAllMocks();
    localStorage.clear();
    gtagMock = vi.fn();
    window.dataLayer = [];
    window.gtag = gtagMock;
    window.__APPOINTZA_GTM_LOADED__ = false;
    (window as unknown as Record<string, unknown>)[DISABLE_KEY] = undefined;
    setWindowPath("/organization/services");
    (window as unknown as Record<string, unknown>)[DISABLE_KEY] = true;
  });

  it("fires business_activated and the Ads event once on the first create, on an admin route", () => {
    const fired = maybeTrackBusinessActivatedFromCreate(
      { is_first_catalog_item: true, organisationid: 42, organisationlocationid: 7 },
      "service",
    );
    expect(fired).toBe(true);

    const ga = eventCalls(BUSINESS_ACTIVATED_EVENT);
    const ads = eventCalls(ADS_BUSINESS_ACTIVATED_EVENT);
    expect(ga).toHaveLength(1);
    expect(ads).toHaveLength(1);
    expect(ga[0][2]).toMatchObject({
      org_id: 42,
      location_id: 7,
      first_item_type: "service",
      transport_type: "beacon",
    });
    expect(ads[0][2]).toMatchObject({ first_item_type: "service", transport_type: "beacon" });

    // Exactly these two events, nothing else (no page_view).
    const names = gtagMock.mock.calls.filter((c) => c[0] === "event").map((c) => c[1]);
    expect(names).toEqual([BUSINESS_ACTIVATED_EVENT, ADS_BUSINESS_ACTIVATED_EVENT]);
    expect(names).not.toContain("page_view");
  });

  it("configures gtag with send_page_view false and loads gtag.js directly, not GTM", () => {
    trackBusinessActivated({ org_id: 5, first_item_type: "room" });
    const config = gtagMock.mock.calls.find((c) => c[0] === "config");
    expect(config?.[1]).toBe(GA4_MEASUREMENT_ID);
    expect(config?.[2]).toMatchObject({ send_page_view: false });
    expect(document.querySelector('script[src*="gtag/js?id=' + GA4_MEASUREMENT_ID + '"]')).not.toBeNull();
    expect(document.querySelector('script[src*="gtm.js"]')).toBeNull();
  });

  it("lifts ga-disable only for the send and restores it after the callback", () => {
    let disabledDuringSend: unknown = null;
    gtagMock.mockImplementation((...args: unknown[]) => {
      if (args[0] === "event") {
        disabledDuringSend = (window as unknown as Record<string, unknown>)[DISABLE_KEY];
      }
    });
    trackBusinessActivated({ org_id: 9, first_item_type: "event" });
    expect(disabledDuringSend).toBe(false);

    const ads = eventCalls(ADS_BUSINESS_ACTIVATED_EVENT)[0][2] as { event_callback?: () => void };
    ads.event_callback?.();
    expect((window as unknown as Record<string, unknown>)[DISABLE_KEY]).toBe(true);

    // Other admin tracking stays suppressed afterwards.
    expect(track("booking_start", { org_id: 9 })).toBe(false);
  });

  it("restores ga-disable via timeout when the callback never runs", () => {
    vi.useFakeTimers();
    trackBusinessActivated({ org_id: 10, first_item_type: "room" });
    expect((window as unknown as Record<string, unknown>)[DISABLE_KEY]).toBe(false);
    vi.advanceTimersByTime(4100);
    expect((window as unknown as Record<string, unknown>)[DISABLE_KEY]).toBe(true);
    vi.useRealTimers();
  });

  it("does not fire on a non-first create (server flag false or missing)", () => {
    expect(maybeTrackBusinessActivatedFromCreate({ is_first_catalog_item: false, organisationid: 1 }, "service")).toBe(false);
    expect(maybeTrackBusinessActivatedFromCreate({ organisationid: 1 }, "event")).toBe(false);
    expect(maybeTrackBusinessActivatedFromCreate(null, "room")).toBe(false);
    expect(gtagMock).not.toHaveBeenCalled();
  });

  it("fires only once per organisation even if the flag comes back true again", () => {
    expect(maybeTrackBusinessActivatedFromCreate({ is_first_catalog_item: true, organisation_id: 3 }, "room")).toBe(true);
    expect(maybeTrackBusinessActivatedFromCreate({ is_first_catalog_item: true, organisation_id: 3 }, "service")).toBe(false);
    expect(localStorage.getItem(businessActivationStorageKey(3))).toBe("1");
    expect(eventCalls(BUSINESS_ACTIVATED_EVENT)).toHaveLength(1);
    // A different organisation is independent.
    expect(maybeTrackBusinessActivatedFromCreate({ is_first_catalog_item: true, organisation_id: 4 }, "event")).toBe(true);
    expect(eventCalls(BUSINESS_ACTIVATED_EVENT)).toHaveLength(2);
  });

  it("scrubs PII from params", () => {
    trackBusinessActivated({ org_id: 11, location_id: "owner@example.com", first_item_type: "service" });
    const params = eventCalls(BUSINESS_ACTIVATED_EVENT)[0][2] as Record<string, unknown>;
    expect(JSON.stringify(params)).not.toContain("owner@example.com");
  });

  describe("create API wrappers", () => {
    it("service insert fires after success when the server says first", async () => {
      vi.spyOn(axios, "post").mockResolvedValue({
        data: { item: { id: 1, organisationid: 21, organisationlocationid: 2, is_first_catalog_item: true } },
      });
      const svc = new OrganisationServicesService();
      await svc.insert(Object.assign(new OrganisationServices(), { organisationid: 21 }));
      expect(eventCalls(BUSINESS_ACTIVATED_EVENT)).toHaveLength(1);
      expect(eventCalls(ADS_BUSINESS_ACTIVATED_EVENT)).toHaveLength(1);
    });

    it("service insert does not fire when the API fails", async () => {
      vi.spyOn(axios, "post").mockRejectedValue(new Error("Request failed"));
      const svc = new OrganisationServicesService();
      await expect(svc.insert(Object.assign(new OrganisationServices(), { organisationid: 22 }))).rejects.toThrow();
      expect(eventCalls(BUSINESS_ACTIVATED_EVENT)).toHaveLength(0);
    });

    it("service save of an existing service (update) never fires", async () => {
      vi.spyOn(axios, "post").mockResolvedValue({
        data: { item: { id: 8, organisationid: 23, is_first_catalog_item: true } },
      });
      const svc = new OrganisationServicesService();
      await svc.save(Object.assign(new OrganisationServices(), { id: 8, organisationid: 23 }));
      expect(eventCalls(BUSINESS_ACTIVATED_EVENT)).toHaveLength(0);
    });

    it("event insert fires for the first item and not for later ones", async () => {
      const post = vi.spyOn(axios, "post").mockResolvedValue({
        data: { item: { id: 1, organisation_id: 31, organisation_location_id: 3, is_first_catalog_item: true } },
      });
      const svc = new EventService();
      await svc.insert(Object.assign(new Event(), { organisation_id: 31 }));
      expect(eventCalls(BUSINESS_ACTIVATED_EVENT)).toHaveLength(1);

      post.mockResolvedValue({
        data: { item: { id: 2, organisation_id: 31, organisation_location_id: 3, is_first_catalog_item: false } },
      });
      await svc.insert(Object.assign(new Event(), { organisation_id: 31 }));
      expect(eventCalls(BUSINESS_ACTIVATED_EVENT)).toHaveLength(1);
    });

    it("event insert does not fire when the API fails", async () => {
      vi.spyOn(axios, "post").mockRejectedValue(new Error("bad"));
      const svc = new EventService();
      await expect(svc.insert(Object.assign(new Event(), { organisation_id: 32 }))).rejects.toThrow();
      expect(eventCalls(BUSINESS_ACTIVATED_EVENT)).toHaveLength(0);
    });

    it("room create fires with first_item_type room", async () => {
      vi.spyOn(axios, "post").mockResolvedValue({
        data: { item: { id: 5, organisation_id: 41, organisation_location_id: 4, is_first_catalog_item: true } },
      });
      const svc = new HospitalityService();
      await svc.saveRoom(Object.assign(new OrganisationRoom(), { id: 0, organisation_id: 41 }));
      const ga = eventCalls(BUSINESS_ACTIVATED_EVENT);
      expect(ga).toHaveLength(1);
      expect(ga[0][2]).toMatchObject({ first_item_type: "room", org_id: 41, location_id: 4 });
    });

    it("room save that fails (error in response) does not fire", async () => {
      vi.spyOn(axios, "post").mockResolvedValue({ data: { item: null, error: "Room number exists" } });
      const svc = new HospitalityService();
      await expect(svc.saveRoom(Object.assign(new OrganisationRoom(), { id: 0, organisation_id: 42 }))).rejects.toThrow();
      expect(eventCalls(BUSINESS_ACTIVATED_EVENT)).toHaveLength(0);
    });

    it("room update never fires", async () => {
      vi.spyOn(axios, "post").mockResolvedValue({
        data: { item: { id: 6, organisation_id: 43, is_first_catalog_item: true } },
      });
      const svc = new HospitalityService();
      await svc.saveRoom(Object.assign(new OrganisationRoom(), { id: 6, organisation_id: 43 }));
      expect(eventCalls(BUSINESS_ACTIVATED_EVENT)).toHaveLength(0);
    });
  });
});
