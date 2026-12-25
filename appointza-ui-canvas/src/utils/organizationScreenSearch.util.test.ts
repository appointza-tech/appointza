import { describe, expect, it } from "vitest";
import { visibleOrganizationScreenSearchItems } from "@/utils/organizationScreenSearch.util";

describe("visibleOrganizationScreenSearchItems", () => {
  it("hides Social, CRM, and owner-only screens from staff without those flags", () => {
    const items = visibleOrganizationScreenSearchItems({
      isStaff: true,
      permissions: {
        editandviewDashboard: true,
        editandviewClients: false,
        editandviewSocial: false,
      },
    });
    const paths = items.map((item) => item.to);
    expect(paths.some((to) => to.startsWith("/organization/social"))).toBe(false);
    expect(paths.some((to) => to.startsWith("/organization/crm"))).toBe(false);
    expect(paths.some((to) => to.startsWith("/organization/hospitality"))).toBe(false);
    expect(paths).toContain("/organization/dashboard");
  });

  it("keeps Social and CRM search hits for permitted staff", () => {
    const items = visibleOrganizationScreenSearchItems({
      isStaff: true,
      permissions: {
        editandviewClients: true,
        editandviewSocial: true,
      },
    });
    const paths = items.map((item) => item.to);
    expect(paths).toContain("/organization/social/calendar");
    expect(paths).toContain("/organization/crm/contacts");
  });
});
