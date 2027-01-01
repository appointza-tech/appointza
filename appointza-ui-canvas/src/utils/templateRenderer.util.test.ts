import { describe, expect, it } from "vitest";
import {
  applyConditionalSection,
  applyLoopSection,
  renderSiteTemplateHtml,
} from "@/utils/templateRenderer.util";
import {
  applyChipToPage,
  generateSitePageFromDescription,
} from "@/utils/templateBuilder/aiSiteGenerator";
import { generateTemplateHtml } from "@/utils/templateBuilder/html";
import {
  buildAiBlockTemplatePrompt,
  buildAiTemplatePrompt,
} from "@/utils/templateVariablesGuide.util";

describe("template sections", () => {
  it("keeps or removes every occurrence of a conditional block", () => {
    const html = "A{{#x}}1{{/x}}B{{#x}}2{{/x}}C";
    expect(applyConditionalSection(html, "{{#x}}", "{{/x}}", true)).toBe("A1B2C");
    expect(applyConditionalSection(html, "{{#x}}", "{{/x}}", false)).toBe("ABC");
  });

  it("strips unmatched markers", () => {
    expect(applyConditionalSection("A{{#x}}B", "{{#x}}", "{{/x}}", true)).toBe("AB");
  });

  it("renders every occurrence of a loop", () => {
    const html = "<ul>{{#s}}<li>{{n}}</li>{{/s}}</ul><ol>{{#s}}<b>{{n}}</b>{{/s}}</ol>";
    const out = applyLoopSection(html, "{{#s}}", "{{/s}}", [{ n: "a" }, { n: "b" }], (tpl, item) =>
      tpl.replaceAll("{{n}}", item.n),
    );
    expect(out).toBe("<ul><li>a</li><li>b</li></ul><ol><b>a</b><b>b</b></ol>");
  });

  it("removes a loop when there are no items", () => {
    expect(applyLoopSection("x{{#s}}y{{/s}}z", "{{#s}}", "{{/s}}", [], (t) => t)).toBe("xz");
  });
});

/** The renderer appends the booking-nav `<script>`; assertions only care about the body. */
const render = (tpl: string, site: never) => renderSiteTemplateHtml(tpl, site).split("\n<script>")[0];

describe("renderSiteTemplateHtml", () => {
  const baseSite = {
    organisationdetail: { id: 26, name: "Wonder", gstnumber: "33ABCDE1234F1Z5" },
    locationdetail: { id: 29, organisationid: 26, name: "Main", email: "hi@wonder.in" },
  } as never;

  it("fills GST and email tokens, including legacy spellings", () => {
    const tpl =
      "{{organisationdetail.name}}|{{organisationgstnumber}}|{{#gstnumber}}GST {{gstnumber}}{{/gstnumber}}|" +
      "{{#organizationemail}}{{organizationemail}}{{/organizationemail}}";
    expect(render(tpl, baseSite)).toBe(
      "Wonder|33ABCDE1234F1Z5|GST 33ABCDE1234F1Z5|hi@wonder.in",
    );
  });

  it("hides GST and email blocks when empty", () => {
    const site = {
      organisationdetail: { id: 26, name: "Wonder", gstnumber: "" },
      locationdetail: { id: 29, organisationid: 26, name: "Main" },
    } as never;
    const tpl = "[{{#gstnumber}}GST{{/gstnumber}}][{{#organisationemail}}mail{{/organisationemail}}]";
    expect(render(tpl, site)).toBe("[][]");
  });

  it("hides reviews and facilities when the payload has none", () => {
    const tpl =
      "{{#hasreviews}}R{{#reviews}}{{comment}}{{/reviews}}{{/hasreviews}}" +
      "{{#hasfacilities}}F{{#facilities}}{{facility_displaytext}}{{/facilities}}{{/hasfacilities}}end";
    expect(render(tpl, baseSite)).toBe("end");
  });

  it("binds organisation logo URL and normalizes lowercase /api/Files/get URLs", () => {
    const site = {
      organisationdetail: { id: 35, name: "Appointza", organisationlogo: 104 },
      locationdetail: { id: 37, organisationid: 35, name: "Main" },
    } as never;
    const tpl =
      '{{#organizationlogo}}<img src="{{ORGANISATION_LOGO_URL}}" />{{/organizationlogo}}' +
      '<img src="{{environment.baseurl}}/api/Files/get?id=83" />';
    const out = render(tpl, site);
    expect(out).toContain("/api/Files/Get?id=104");
    expect(out).toContain("/api/Files/Get?id=83");
    expect(out).not.toContain("/api/Files/get?id=83");
  });

  it("includes all sections in Describe your website prompt & generated HTML and hides 0-data sections", () => {
    const htmlPrompt = buildAiTemplatePrompt({
      organisationId: 35,
      organisationName: "Napz",
      organisationLogoId: 104,
      locationId: 37,
      locationName: "Main",
      chips: ["rooms", "gallery", "colours", "maps", "packages", "events"],
    });
    expect(htmlPrompt).toContain("Add rooms section");
    expect(htmlPrompt).toContain("Add gallery");
    expect(htmlPrompt).toContain("Change colours");
    expect(htmlPrompt).toContain("Add Google Maps");
    expect(htmlPrompt).toContain("Add packages");
    expect(htmlPrompt).toContain("Add events");
    expect(htmlPrompt).toContain("ALWAYS include ALL Appointza live-data sections");

    const blocksPrompt = buildAiBlockTemplatePrompt({
      organisationId: 35,
      organisationName: "Napz",
      organisationLogoId: 104,
      locationId: 37,
      locationName: "Main",
      chips: ["rooms", "maps"],
    });
    expect(blocksPrompt).toContain("Include ALL of these blocks");

    const generated = generateSitePageFromDescription("Luxury hill stay", ["colours"], {
      organisationName: "Napz",
    });
    const recolored = applyChipToPage(generated, "colours");
    expect(recolored.themeColors?.primary).not.toBe(generated.themeColors?.primary);

    const templateHtml = generateTemplateHtml(recolored, "Napz");
    expect(templateHtml).toContain("{{#hasrooms}}");
    expect(templateHtml).toContain("{{#haslocationimages}}");
    expect(templateHtml).toContain("{{#haspackages}}");
    expect(templateHtml).toContain("{{#hasevents}}");
    expect(templateHtml).toContain("{{#coordinates}}");
    expect(templateHtml).toContain(recolored.themeColors!.primary);

    // With 0 data for rooms, packages, events, gallery, and coordinates -> none render.
    const emptySite = {
      organisationdetail: { id: 35, name: "Napz" },
      locationdetail: { id: 37, organisationid: 35, name: "Main", latitude: 0, longitude: 0 },
      orgnaisatinservice: [],
      hospitality_rooms: [],
    } as never;
    const bound = renderSiteTemplateHtml(templateHtml, emptySite);
    expect(bound).not.toContain("id=\"rooms\"");
    expect(bound).not.toContain("id=\"packages\"");
    expect(bound).not.toContain("id=\"events\"");
    expect(bound).not.toContain("id=\"gallery\"");
    expect(bound).not.toContain("output=embed");
  });

  it("binds asset images for nearby places and guest services and includes guest image + CSS in HTML & prompts", () => {
    const htmlPrompt = buildAiTemplatePrompt({
      organisationId: 35,
      organisationName: "Napz",
      organisationLogoId: 104,
      locationId: 37,
      locationName: "Main",
    });
    expect(htmlPrompt).toContain("{{guest.image_url}}");
    expect(htmlPrompt).toContain("{{#guest_image}}");
    expect(htmlPrompt).toContain("{{#place_image}}");

    const generated = generateSitePageFromDescription("Luxury stay", [], {
      organisationName: "Napz",
    });
    const generatedHtml = generateTemplateHtml(generated, "Napz");
    expect(generatedHtml).toContain(".appointza-guest-services-grid");
    expect(generatedHtml).toContain(".appointza-guest-service-body");
    expect(generatedHtml).toContain("{{#guest_image}}");

    const site = {
      organisationdetail: { id: 35, name: "Napz" },
      locationdetail: { id: 37, organisationid: 35, name: "Main" },
      hospitality_profile: {
        nearby_places: [
          { name: "Hilltop", distance: "2 km", image_url: "/api/Files/Get?id=201" },
          { name: "Lake", distance: "4 km", image_url: "" },
        ],
        guest_services: [
          {
            id: "gs-1",
            name: "Airport Pickup",
            price: "500",
            is_active: true,
            image_url: "/api/Files/Get?id=202",
          },
          {
            id: "gs-2",
            name: "Early Check-in",
            price: "",
            is_active: true,
            image_url: "",
          },
        ],
      },
    } as never;
    const out = render(generatedHtml, site);
    expect(out).toContain("/api/Files/Get?id=201");
    expect(out).toContain("/api/Files/Get?id=202");
    expect(out).toContain("₹500");
    expect(out).toContain("Complimentary");
    expect(out).not.toContain('src=""');
  });
});
