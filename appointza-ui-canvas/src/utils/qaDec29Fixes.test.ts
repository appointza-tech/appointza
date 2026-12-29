import { describe, expect, it } from "vitest";
import { formatEventTime12h, formatEventTimeRange } from "./eventDate.util";
import { injectContactFormSupport } from "./templateContactForm.util";
import { renderSiteTemplateHtml } from "./templateRenderer.util";
import type { SiteDetailsItem } from "@/models/sitedetail.model";

describe("Dec 29 QA frontend fixes", () => {
  it("formats 24h event start/end times to 12h range", () => {
    expect(formatEventTime12h("18:00")).toBe("6:00 PM");
    expect(formatEventTime12h("09:30")).toBe("9:30 AM");
    expect(formatEventTimeRange({ start_time: "18:00", end_time: "19:30" })).toBe("6:00 PM – 7:30 PM");
    expect(formatEventTimeRange({ timing_config: { StartTime: "10:00", EndTime: "12:00" } })).toBe("10:00 AM – 12:00 PM");
  });

  it("injectContactFormSupport preserves numeric org id 35 without $135 regex corruption", () => {
    const html = '<section id="contact"><form class="az-form"><input type="hidden" name="organisation_id" value="0" /><button type="submit">Send</button></form></section>';
    const out = injectContactFormSupport(html, 35, "https://appointza.com");
    expect(out).not.toContain("$135");
    expect(out).toContain('name="organisation_id" value="35"');
  });

  it("renderSiteTemplateHtml formats Free events, service durations, event schedule, and strips placeholders", () => {
    const site = {
      organisationdetail: { id: 35, name: "Napz", notes: "", organisationlogo: 104 },
      locationdetail: { id: 37, organisationid: 35, city: "Panruti", email: "", whatsapp_mobile: "" },
      orgnaisatinservice: [
        { id: 1, Servicename: "Quick", prize: 500, timetaken: 30, notes: "" },
        { id: 2, Servicename: "Full", prize: 1000, timetaken: 60, notes: "" },
      ],
      OrganisationServiceTiming: [],
      events: [
        {
          id: 9,
          event_name: "Sunset Yoga",
          event_type: "single",
          event_date: "2026-12-30",
          start_time: "18:00",
          end_time: "19:30",
          entry_amount: 0,
          remainingslot: 15,
        },
      ],
    } as unknown as SiteDetailsItem;

    const template = `
      <img src="{{ORGANISATION_LOGO_URL}}" alt="logo" />
      <section id="about"><p>Write a short story about your business.</p></section>
      <section id="reviews"><div>Customer A</div><div>Customer B</div></section>
      <p>Experience the quiet rhythm of nature at .</p>
      <p>, panruti/cuddalore</p>
      <a href="tel:">Call</a>
      <a href="mailto: ">Mail</a>
      {{#orgnaisatinservice}}<div>{{Servicename}} {{timetaken}} ({{timetaken}} min)</div>{{/orgnaisatinservice}}
      {{#events}}<div><h3>{{event_name}}</h3><p>₹{{entry_amount}}</p></div>{{/events}}
    `;

    const rendered = renderSiteTemplateHtml(template, site, { isEditorPreview: false });
    expect(rendered).toContain("30 min");
    expect(rendered).not.toContain("30 min min");
    expect(rendered).toContain("1 hr");
    expect(rendered).toContain("Free");
    expect(rendered).not.toContain("₹0");
    expect(rendered).toContain("6:00 PM – 7:30 PM");
    expect(rendered).not.toContain("Write a short story");
    expect(rendered).not.toContain("Customer A");
    expect(rendered).not.toContain("at .");
    expect(rendered).toContain("<p>panruti/cuddalore</p>");
    expect(rendered).not.toContain('href="tel:"');
    expect(rendered).not.toContain('href="mailto:');
    expect(rendered).toContain("onerror=");
  });
});
