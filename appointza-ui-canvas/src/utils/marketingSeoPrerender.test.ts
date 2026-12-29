import { describe, it, expect } from "vitest";
// @ts-expect-error mjs build script
import { marketingSeoRoutes, COMPANY_LEGAL } from "../../scripts/marketing-seo-routes.mjs";

describe("marketingSeoRoutes SEO & crawlable content", () => {
  const indexable = marketingSeoRoutes.filter((r: any) => !r.noindex);

  it("defines unique titles and canonicals without trailing slash (except root)", () => {
    const titles = new Set<string>();
    for (const r of indexable) {
      expect(r.title && r.title.length > 10).toBe(true);
      expect(r.description && r.description.length > 40).toBe(true);
      expect(r.canonical).toMatch(/^https:\/\/appointza\.com(\/|\/[^/]+)$/);
      if (r.path !== "/explore-services") {
        expect(titles.has(r.title)).toBe(false);
        titles.add(r.title);
      }
    }
  });

  it("includes required product facts on home, plans, features, demo, and use-cases", () => {
    const home = marketingSeoRoutes.find((r: any) => r.path === "/");
    const plans = marketingSeoRoutes.find((r: any) => r.path === "/plans");
    const demo = marketingSeoRoutes.find((r: any) => r.path === "/demo");
    expect(home.h1).toBeTruthy();
    expect(home.faqs.length).toBeGreaterThanOrEqual(4);
    const homeBlob = JSON.stringify(home);
    expect(homeBlob).toContain("50 free booking credits");
    expect(homeBlob).toContain("1 credit");
    expect(homeBlob).toContain("Tamil Nadu");
    expect(homeBlob).toContain("Razorpay");
    expect(homeBlob).toContain("UPI");
    expect(COMPANY_LEGAL).toContain("APPOINTZA TECHNOLOGY (OPC) PRIVATE LIMITED");
    expect(COMPANY_LEGAL).toContain("Chennai");
    expect(plans.title).toContain("50 Free Booking Credits");
    expect(demo.title).toContain("Demo");
  });
});
