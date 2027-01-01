import { describe, expect, it, vi } from "vitest";
import axios from "axios";
import { AxiosHelperUtils } from "@/utils/axioshelper.utils";
import { parsePublicNearbyPlace } from "@/models/nearbyPlace.model";
import { firstIncompleteSetupStep } from "@/utils/organizationOnboarding.util";
import { countDaySlotStats } from "@/utils/appointmentBookingTime.util";
import { renderSiteTemplateHtml } from "@/utils/templateRenderer.util";
import {
  formatNearbyDistance,
  formatNearbyTravelTime,
  formatPublicInrPrice,
  publicHospitalityCategory,
} from "@/utils/hospitalityTemplate.util";

describe("audit regression fixes", () => {
  it("does not fire session-expired for an anonymous 401", async () => {
    localStorage.clear();
    const expiredSpy = vi.fn();
    window.addEventListener("appointza:session-expired", expiredSpy);
    vi.spyOn(axios, "post").mockRejectedValue({
      isAxiosError: true,
      response: { status: 401, data: { message: "Unauthorized" } },
    });
    const http = new AxiosHelperUtils();
    await expect(http.post("/api/OrganisationServiceTiming/select", {})).rejects.toBeTruthy();
    window.removeEventListener("appointza:session-expired", expiredSpy);
    expect(expiredSpy).not.toHaveBeenCalled();
  });

  it("keeps nearby place image_url in the public mapper", () => {
    const place = parsePublicNearbyPlace({
      id: 1,
      name: "Panruti Bus Stand",
      category: "bus_stand",
      distance_text: "1 km",
      image_url: "/api/Files/Get?id=128",
      sort_order: 1,
    });
    expect(place?.image_url).toBe("/api/Files/Get?id=128");
  });

  it("points resume setup at the first unchecked step", () => {
    const next = firstIncompleteSetupStep([
      { label: "Choose what you offer", done: true, route: "/offerings" },
      { label: "Add your offerings", done: false, route: "/organization/services?kind=events" },
      { label: "Website address", done: false, route: "/organization/custom-domain" },
    ]);
    expect(next?.route).toBe("/organization/services?kind=events");
  });

  it("does not count past empty slots as booked", () => {
    const now = new Date("2026-12-31T12:11:00Z"); // 17:41 IST
    const today = new Date(2026, 11, 31);
    const stats = countDaySlotStats(
      [
        { fromtime: "09:00:00", remaining: 1, capacity: 1 },
        { fromtime: "18:00:00", remaining: 1, capacity: 1 },
      ],
      today,
      now,
    );
    expect(stats.availableSeats).toBe(1);
    expect(stats.bookedSeats).toBe(0);
  });

  it("formats public prices, units, and hides category other", () => {
    expect(formatPublicInrPrice("3999")).toBe("₹3,999");
    expect(formatNearbyDistance("2")).toBe("2 km");
    expect(formatNearbyTravelTime("5")).toBe("5 min");
    expect(publicHospitalityCategory("other")).toBe("");
  });

  it("renders one guest-service image and stay booking links", () => {
    const html = renderSiteTemplateHtml(
      `<header>{{organisationdetail.name}}</header>
       <a href="#events">Experiences</a>
       <a href="/book-appointment/35/37">Book a stay</a>
       <section id="services"></section>
       {{#guest_services}}<article class="guest-service-card"><div class="card-body">{{guest.name}} {{guest.price}}</div></article>{{/guest_services}}`,
      {
        organisationdetail: { id: 35, name: "APPOINTZA TECHNOLOGY (OPC) PRIVATE LIMITED" },
        locationdetail: { id: 37, organisationid: 35, name: "napz" },
        hospitality_rooms: [{ id: 103, room_number: "103", isactive: true }],
        hospitality_profile: {
          guest_services: [
            {
              id: "gs-1",
              name: "Pickup",
              price: "500",
              category: "other",
              is_active: true,
              image_url: "/api/Files/Get?id=121",
            },
          ],
        },
      } as never,
    );
    expect(html).toContain("napz");
    expect(html.match(/appointza-guest-service-media/g)?.length ?? 0).toBe(1);
    expect(html).toContain("/book?organisationId=35");
    expect(html).toContain('id="events"');
  });
});
