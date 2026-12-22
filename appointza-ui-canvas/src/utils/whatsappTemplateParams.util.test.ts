import { describe, expect, it } from "vitest";
import {
  applyTemplatePreview,
  buildBodyParametersFromLead,
  collectTemplatePlaceholders,
  leadFieldsFromContact,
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

  it("renders live preview from body params", () => {
    const preview = applyTemplatePreview("Hello {{1}} at {{2}}", ["Ada", "Bengaluru"]);
    expect(preview).toBe("Hello Ada at Bengaluru");
  });
});
