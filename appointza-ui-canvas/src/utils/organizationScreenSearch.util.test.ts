import { describe, expect, it } from "vitest";
import { visibleOrganizationScreenSearchItems } from "@/utils/organizationScreenSearch.util";
import { crmFeatures } from "@/utils/crmFeatures.util";
import { resolveAssistantRoute } from "@/utils/assistantScreens";

describe("visibleOrganizationScreenSearchItems", () => {
  it("hides CRM screens when CRM is disabled", () => {
    expect(crmFeatures.enabled).toBe(false);
    const items = visibleOrganizationScreenSearchItems({
      isSuperAdmin: true,
      isStaff: false,
    });
    const paths = items.map((item) => item.to);
    expect(paths.some((to) => to.startsWith("/organization/crm"))).toBe(false);
    expect(paths).not.toContain("/organization/profile?tab=whatsapp");
    expect(paths).not.toContain("/organization/profile?tab=email");
    expect(resolveAssistantRoute("crm")).toBeNull();
    expect(resolveAssistantRoute("leads")).toBeNull();
    expect(resolveAssistantRoute(undefined, "/organization/crm")).toBeNull();
  });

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
    expect(paths.some((to) => to.startsWith("/organization/clients"))).toBe(false);
    expect(paths.some((to) => to.startsWith("/organization/hospitality"))).toBe(false);
    expect(paths).toContain("/organization/dashboard");
  });

  it("keeps Social and Customers search hits for permitted staff while hiding CRM", () => {
    const items = visibleOrganizationScreenSearchItems({
      isStaff: true,
      permissions: {
        editandviewClients: true,
        editandviewSocial: true,
      },
    });
    const paths = items.map((item) => item.to);
    expect(paths).toContain("/organization/social/calendar");
    expect(paths).toContain("/organization/clients");
    expect(paths.some((to) => to.startsWith("/organization/crm"))).toBe(false);
  });
});
