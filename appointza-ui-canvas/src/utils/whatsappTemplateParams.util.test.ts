import { describe, expect, it } from "vitest";
import {
  applyTemplatePreview,
  buildBodyParametersFromLead,
  collectTemplatePlaceholders,
  fillStoredTemplateText,
  leadFieldsFromContact,
  parseTemplateMappingKeys,
} from "./whatsappTemplateParams.util";

describe("whatsappTemplateParams", () => {
  it("collects ordered placeholders", () => {
    expect(collectTemplatePlaceholders("Hi {{1}}, visit {{3}} near {{2}}")).toEqual([1, 2, 3]);
  });

  it("builds multi-variable payload with fallbacks for missing lead fields", () => {
    const lead = leadFieldsFromContact({
      name: "Priya",
      business_name: "",
      city: "",
      mobile: "919876543210",
    });
    const params = buildBodyParametersFromLead([1, 2, 3], lead, {
      2: "your property",
      3: "your area",
    });
    expect(params).toEqual(["Priya", "your property", "your area"]);
    expect(params.every((p) => p.trim().length > 0)).toBe(true);
  });

  it("maps {{1}} to contact name and {{2}} to business name", () => {
    const lead = leadFieldsFromContact({
      name: "Priya",
      business_name: "Green World Homestay",
      owner_name: "Suresh",
      mobile: "919876543210",
    });
    expect(buildBodyParametersFromLead([1, 2], lead)).toEqual([
      "Priya",
      "Green World Homestay",
    ]);
  });

  it("maps stay outreach {{2}} to the lead business, not the organisation", () => {
    const keys = parseTemplateMappingKeys(
      JSON.stringify([
        { index: 1, mapping_key: "customer_name" },
        { index: 2, mapping_key: "organisation_name" },
      ]),
      [1, 2],
      "MARKETING",
      "Hi {{1}}, saw {{2}} on Google Maps. Want a sample for {{2}}?",
    );
    expect(keys).toEqual({ 1: "customer_name", 2: "business_name" });
  });

  it("uses the saved template mapping for every placeholder", () => {
    const lead = leadFieldsFromContact({
      name: "Priya",
      business_name: "Kavi Beauty Parlour",
      city: "Chennai",
    });
    const keys = parseTemplateMappingKeys(
      JSON.stringify([
        { index: 1, mapping_key: "lead_name" },
        { index: 2, mapping_key: "city" },
      ]),
      [1, 2],
    );
    expect(buildBodyParametersFromLead([1, 2], lead, {}, keys)).toEqual([
      "Priya",
      "Chennai",
    ]);
  });

  it("renders live preview from body params", () => {
    const preview = applyTemplatePreview("Hello {{1}} at {{2}}", ["Ada", "Bengaluru"]);
    expect(preview).toBe("Hello Ada at Bengaluru");
  });

  it("fills stored inbox template text instead of leaving {{1}}", () => {
    const lead = leadFieldsFromContact({
      name: "7 Hills Service Apartments",
      business_name: "7 Hills Service Apartments",
    });
    expect(
      fillStoredTemplateText(
        "Hi {{1}}, saw {{2}} on Google Maps. We help homestays.",
        lead,
      ),
    ).toBe(
      "Hi 7 Hills Service Apartments, saw 7 Hills Service Apartments on Google Maps. We help homestays.",
    );
  });
});
