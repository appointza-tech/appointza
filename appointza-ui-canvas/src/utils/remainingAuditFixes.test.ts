import { describe, expect, it } from "vitest";
import { formatAppointzaInr } from "@/utils/appointzaFormatters";
import {
  isHiddenPublicCategory,
  isHiddenPublicOrganisation,
  isHiddenPublicService,
} from "@/utils/publicListingFilter.util";
import { renderSiteTemplateHtml } from "@/utils/templateRenderer.util";

describe("remaining audit fixes", () => {
  it("formats rupees with Indian grouping", () => {
    expect(formatAppointzaInr(1800)).toBe("₹1,800");
    expect(formatAppointzaInr(100000)).toBe("₹1,00,000");
  });

  it("hides known public test listings", () => {
    expect(isHiddenPublicOrganisation("Test1")).toBe(true);
    expect(isHiddenPublicService("QA Haircut")).toBe(true);
    expect(isHiddenPublicCategory("Lead Intelligence Field")).toBe(true);
    expect(isHiddenPublicOrganisation("napz")).toBe(false);
  });

  it("injects rooms nav and repairs dead Book anchors", () => {
    const html = renderSiteTemplateHtml(
      `<header><nav><a href="#services">Services</a></nav></header>
       <a href="#book">Book</a>
       <section id="services"></section>`,
      {
        organisationdetail: { id: 35, name: "napz" },
        locationdetail: { id: 37, organisationid: 35, name: "napz" },
        hospitality_rooms: [{ id: 103, room_number: "103", room_name: "Deluxe", isactive: true }],
      } as never,
    );
    expect(html).toContain('href="#rooms"');
    expect(html).toContain("/book?roomId=");
    expect(html).not.toContain('href="#book"');
  });
});
