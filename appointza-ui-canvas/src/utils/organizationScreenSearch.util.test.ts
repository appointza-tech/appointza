import { describe, expect, it } from "vitest";
import { filterOrganizationScreens, visibleOrganizationScreenSearchItems } from "@/utils/organizationScreenSearch.util";
import { SOCIAL_ACCOUNTS_ENABLED, isDisabledSocialPath } from "@/utils/socialFeatures.util";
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

  it("keeps Customers search hits for permitted staff while hiding Social and CRM", () => {
    const items = visibleOrganizationScreenSearchItems({
      isStaff: true,
      permissions: {
        editandviewClients: true,
        editandviewSocial: true,
      },
    });
    const paths = items.map((item) => item.to);
    expect(paths.some((to) => to.startsWith("/organization/social"))).toBe(false);
    expect(paths).toContain("/organization/clients");
    expect(paths.some((to) => to.startsWith("/organization/crm"))).toBe(false);
  });

  it("hides every Social screen when Social is disabled", () => {
    expect(SOCIAL_ACCOUNTS_ENABLED).toBe(false);
    for (const opts of [{}, { isSuperAdmin: true }, { isStaff: true, permissions: { editandviewSocial: true } }]) {
      const items = visibleOrganizationScreenSearchItems(opts);
      expect(items.some((item) => item.to.startsWith("/organization/social"))).toBe(false);
    }
    for (const query of ["", "social", "social accounts", "salespilot", "bluesky"]) {
      expect(
        filterOrganizationScreens(query).some((item) => item.to.startsWith("/organization/social")),
      ).toBe(false);
    }
    expect(isDisabledSocialPath("/organization/social")).toBe(true);
    expect(isDisabledSocialPath("/organization/social/accounts?oauth=connected")).toBe(true);
    expect(isDisabledSocialPath("/organization/dashboard")).toBe(false);
  });
});
