import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { resolveOrganisationId } from "@/utils/organisationContext.util";
import {
  mergeOrganisationAppointmentSettings,
  parseOrganisationAppointmentSettings,
} from "@/utils/organisationAppointmentSettings.util";
import {
  bookingsNavVisible,
  catalogNavLabel,
  catalogServicesNavTo,
  defaultOfferingsForOrganisationType,
  mergeCatalogOfferingsIntoAttributes,
  normalizeCatalogTab,
  onboardingOfferingInCatalog,
  organisationTypeFromCatalogOfferings,
  parseCatalogOfferings,
  resolveInitialCatalogOfferings,
} from "@/utils/organisationCatalogOfferings.util";
import {
  buildTemplateBuilderPath,
  isOrganizationOnboardingRoute,
  locationHasAssignedOrgTemplate,
  onboardingOfferingCreateRoute,
  onboardingOfferingToCatalogKind,
  onboardingWizardStepRoute,
  organizationTemplatesRoute,
  orgHasWebsiteFromLocations,
  readOnboardingCompleteCache,
  SYSTEM_DEFAULT_LOCATION_TEMPLATE_ID,
  writeOnboardingCompleteCache,
} from "@/utils/organizationOnboarding.util";
import {
  buildOrganisationCustomUrlHost,
  buildOrganisationPublicSiteUrl,
  buildOrganisationTemplateBookingUrl,
  extractOrganisationCustomSubdomain,
  isOrgLocTempId,
} from "@/utils/orgPublicSiteUrl.util";
import {
  formatOrganisationLocationLabel,
  persistOrganisationLocationSelection,
} from "@/utils/organisationLocationSelection.util";
import {
  businessOnboardingRouteForStep,
  clearPendingBusinessOnboarding,
  clearRegisterCreateReturn,
  isPendingBusinessOnboarding,
  isRegisterCreateFlow,
  isRegisterOnboardingPath,
  markPendingBusinessOnboarding,
  readRegisterCreateOffering,
  readRegisterCreateReturn,
  stashRegisterCreateReturn,
} from "@/utils/businessOnboarding.util";
import { OrganisationLocation } from "@/models/organisationlocation.model";

describe("Organisation utilities", () => {
  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  describe("organisationContext.util", () => {
    it("prefers positive user organisationid and falls back to stored user_context", () => {
      localStorage.setItem("user_context", JSON.stringify({ organisationid: 42 }));
      expect(resolveOrganisationId(15)).toBe(15);
      expect(resolveOrganisationId(0)).toBe(42);
      expect(resolveOrganisationId(undefined)).toBe(42);
    });
  });

  describe("organisationAppointmentSettings.util", () => {
    it("parses defaults, numbers, strings, and malformed JSON safely", () => {
      expect(parseOrganisationAppointmentSettings(null)).toEqual({
        hasCounter: false,
        hasOpenbefore: false,
        counter: 1,
        openbefore: 0,
      });

      expect(
        parseOrganisationAppointmentSettings(
          JSON.stringify({ appointment_counter: 5, appointment_openbefore: "14" }),
        ),
      ).toEqual({
        hasCounter: true,
        hasOpenbefore: true,
        counter: 5,
        openbefore: 14,
      });

      expect(parseOrganisationAppointmentSettings("{broken")).toEqual({
        hasCounter: false,
        hasOpenbefore: false,
        counter: 1,
        openbefore: 0,
      });
    });

    it("merges appointment settings while preserving other attributes and clamping invalid values", () => {
      const merged = mergeOrganisationAppointmentSettings(
        JSON.stringify({ catalog_offerings: ["services"] }),
        { counter: 0, openbefore: -3 },
      );
      expect(JSON.parse(merged)).toEqual({
        catalog_offerings: ["services"],
        appointment_counter: 1,
        appointment_openbefore: 0,
      });
    });
  });

  describe("organisationCatalogOfferings.util", () => {
    it("parses, merges, and derives organisation_type from offerings", () => {
      expect(parseCatalogOfferings(JSON.stringify({ catalog_offerings: ["rooms", "invalid", "services"] }))).toEqual([
        "rooms",
        "services",
      ]);

      const merged = mergeCatalogOfferingsIntoAttributes(
        JSON.stringify({ appointment_counter: 2 }),
        ["rooms", "services"],
      );
      expect(JSON.parse(merged)).toEqual({
        appointment_counter: 2,
        catalog_offerings: ["services", "rooms"],
      });

      expect(organisationTypeFromCatalogOfferings(["services"])).toBe("service");
      expect(organisationTypeFromCatalogOfferings(["rooms"])).toBe("hospitality");
      expect(organisationTypeFromCatalogOfferings(["services", "rooms"])).toBe("both");
    });

    it("resolves initial offerings, navigation routes, and labels", () => {
      expect(defaultOfferingsForOrganisationType("hospitality")).toEqual(["rooms"]);
      expect(defaultOfferingsForOrganisationType("both")).toEqual(["services", "rooms"]);
      expect(resolveInitialCatalogOfferings(null, "hospitality")).toEqual(["rooms"]);
      expect(
        resolveInitialCatalogOfferings(JSON.stringify({ catalog_offerings: ["services"] }), "both"),
      ).toEqual(["services", "rooms"]);
      expect(
        resolveInitialCatalogOfferings(JSON.stringify({ catalog_offerings: ["services", "rooms"] }), "both"),
      ).toEqual(["services", "rooms"]);

      expect(normalizeCatalogTab("events", ["services", "events"])).toBe("events");
      expect(normalizeCatalogTab("rooms", ["services"])).toBe("services");

      expect(onboardingOfferingInCatalog("stay", ["rooms"])).toBe(true);
      expect(onboardingOfferingInCatalog("classes", ["events"])).toBe(true);
      expect(onboardingOfferingInCatalog("stay", ["services"])).toBe(false);

      expect(catalogNavLabel(["services", "events", "rooms"])).toBe("Services & Events");
      expect(catalogServicesNavTo(["rooms"])).toBe("/organization/hospitality?section=room-status");
      expect(catalogServicesNavTo(["services", "events"])).toBe("/organization/services?kind=services");
      expect(bookingsNavVisible(["rooms"])).toBe(true);
      expect(bookingsNavVisible([])).toBe(false);
    });
  });

  describe("organizationOnboarding.util & businessOnboarding.util", () => {
    it("identifies onboarding routes, templates, and offering create paths", () => {
      expect(isOrganizationOnboardingRoute("/organization/onboarding")).toBe(true);
      expect(isOrganizationOnboardingRoute("/register/offerings")).toBe(true);
      expect(isOrganizationOnboardingRoute("/organization/dashboard")).toBe(false);

      expect(organizationTemplatesRoute(true)).toBe("/organization/profile?tab=templates");
      expect(organizationTemplatesRoute(false)).toBe("/organization/templates");

      const ownedTemplates = new Set<number>([105]);
      expect(locationHasAssignedOrgTemplate(SYSTEM_DEFAULT_LOCATION_TEMPLATE_ID, ownedTemplates)).toBe(false);
      expect(locationHasAssignedOrgTemplate(105, ownedTemplates)).toBe(true);
      expect(orgHasWebsiteFromLocations([{ templateid: 60 }, { templateid: 105 }], ownedTemplates)).toBe(true);

      expect(buildTemplateBuilderPath(12, 105)).toBe("/organization/template-builder?locationId=12&templateId=105");
      expect(onboardingOfferingCreateRoute("stay")).toBe("/organization/hospitality?section=room-status");
      expect(onboardingOfferingCreateRoute("other")).toBeNull();
      expect(onboardingOfferingToCatalogKind("classes")).toBe("events");
      expect(onboardingWizardStepRoute("timing")).toBe("/organization/timing");

      writeOnboardingCompleteCache(26, true);
      expect(readOnboardingCompleteCache(26)).toBe(true);
      writeOnboardingCompleteCache(26, false);
      expect(readOnboardingCompleteCache(26)).toBe(false);
    });

    it("tracks pending business onboarding and create return stashes in sessionStorage", () => {
      markPendingBusinessOnboarding();
      expect(isPendingBusinessOnboarding()).toBe(true);

      stashRegisterCreateReturn("/register/create", "services");
      expect(isRegisterCreateFlow()).toBe(true);
      expect(readRegisterCreateReturn()).toBe("/register/create");
      expect(readRegisterCreateOffering()).toBe("services");

      clearRegisterCreateReturn();
      expect(isRegisterCreateFlow()).toBe(false);

      clearPendingBusinessOnboarding();
      expect(isPendingBusinessOnboarding()).toBe(false);

      expect(businessOnboardingRouteForStep("domain")).toBe("/register/domain");
      expect(businessOnboardingRouteForStep("timing")).toBe("/organization/timing");
      expect(isRegisterOnboardingPath("/register/website")).toBe(true);
    });
  });

  describe("orgPublicSiteUrl.util & organisationLocationSelection.util", () => {
    it("builds organisation public URLs, extracts subdomains, and validates location GUIDs", () => {
      expect(buildOrganisationCustomUrlHost({ customUrl: "https://Aura-Salon.appointza.com/book" })).toBe(
        "aurasalon.appointza.com",
      );
      expect(buildOrganisationPublicSiteUrl({ customUrl: "aurasalon" })).toBe("https://aurasalon.appointza.com");

      expect(extractOrganisationCustomSubdomain("aurasalon.appointza.com")).toBe("aurasalon");
      expect(extractOrganisationCustomSubdomain("aurasalon.localhost:5000")).toBe("aurasalon");
      expect(extractOrganisationCustomSubdomain("www.appointza.com")).toBeNull();

      const validGuid = "123e4567-e89b-42d3-a456-426614174000";
      expect(isOrgLocTempId(validGuid)).toBe(true);
      expect(isOrgLocTempId("not-a-guid")).toBe(false);
      expect(buildOrganisationTemplateBookingUrl(validGuid)).toContain(`/template/${validGuid}`);
    });

    it("formats location labels and persists selected location with custom events", () => {
      const location = Object.assign(new OrganisationLocation(), {
        id: 29,
        organisationid: 26,
        name: "Adyar Branch",
        city: "Chennai",
        addressline1: "12 MG Road",
      });

      expect(formatOrganisationLocationLabel(location)).toBe("Adyar Branch — Chennai");

      localStorage.setItem("user_context", JSON.stringify({ userid: 5, organisationid: 26 }));
      const refreshAuth = vi.fn();
      const events: string[] = [];
      window.addEventListener("userContextUpdated", () => events.push("userContextUpdated"));
      window.addEventListener("organizationlocationidChanged", () => events.push("organizationlocationidChanged"));

      persistOrganisationLocationSelection(location, { refreshAuth });

      expect(localStorage.getItem("organizationlocationid")).toBe("29");
      const updatedCtx = JSON.parse(localStorage.getItem("user_context") || "{}");
      expect(updatedCtx.organisationlocationid).toBe(29);
      expect(updatedCtx.organisationlocationname).toBe("Adyar Branch — Chennai");
      expect(events).toEqual(["userContextUpdated", "organizationlocationidChanged"]);
      expect(refreshAuth).toHaveBeenCalledTimes(1);
    });
  });
});
