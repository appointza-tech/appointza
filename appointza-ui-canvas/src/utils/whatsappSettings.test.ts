import { readFileSync } from "node:fs";
import { resolve } from "node:path";
import { describe, expect, it } from "vitest";

describe("WhatsAppIntegrationSettings copy", () => {
  it("does not expose developer appsettings or config key text to business owners", () => {
    const source = readFileSync(
      resolve(process.cwd(), "src/pages/organization/WhatsAppIntegrationSettings.tsx"),
      "utf8",
    );
    expect(source).not.toMatch(/appsettings\.json/i);
    expect(source).not.toContain("whatsapp.verify_token");
    expect(source).not.toContain("whatsapp.app_secret");
    expect(source).not.toContain("ApplicationSettings:");
  });
});
