import { describe, expect, it } from "vitest";
import { normalizeGoogleMapsHref } from "@/utils/googleMapsHref.util";

describe("normalizeGoogleMapsHref", () => {
  it("prefixes path-only /maps/dir links so they do not open on localhost", () => {
    const href = normalizeGoogleMapsHref({
      googlelocation:
        "/maps/dir/?api=1&destination=Panruti&destination_place_id=&travelmode=driving",
    });
    expect(href).toBe(
      "https://www.google.com/maps/dir/?api=1&destination=Panruti&destination_place_id=&travelmode=driving",
    );
  });

  it("keeps absolute Google Maps URLs", () => {
    const href = normalizeGoogleMapsHref({
      googlelocation: "https://www.google.com/maps?q=11.77,79.55",
    });
    expect(href).toBe("https://www.google.com/maps?q=11.77,79.55");
  });

  it("prefers geolocation_url over address text", () => {
    const href = normalizeGoogleMapsHref({
      googlelocation: "2nd Floor, Panruti",
      geolocation_url: "https://www.google.com/maps?q=1,2",
    });
    expect(href).toBe("https://www.google.com/maps?q=1,2");
  });

  it("builds directions from plain address text", () => {
    const href = normalizeGoogleMapsHref({
      googlelocation: "Cuddalore Main Road, Panruti",
    });
    expect(href).toContain("https://www.google.com/maps/dir/?api=1&destination=");
    expect(href).toContain(encodeURIComponent("Cuddalore Main Road, Panruti"));
  });

  it("falls back to lat/lng", () => {
    expect(
      normalizeGoogleMapsHref({
        latitude: 11.77,
        longitude: 79.55,
      }),
    ).toBe("https://www.google.com/maps?q=11.77,79.55");
  });
});
