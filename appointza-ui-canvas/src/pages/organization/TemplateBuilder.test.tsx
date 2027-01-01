import { describe, it, expect, vi, afterEach } from "vitest";
import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import {
  shouldOpenInBlocksMode,
  requiresOverwriteConfirmation,
  applyThemeOverrideToHtml,
  TEMPLATE_THEME_PRESETS,
} from "@/utils/templateBuilder/builderHelpers";
import TemplateBuilderInner from "./TemplateBuilder";

const mockSelectRef = vi.fn();
const mockUpdateRef = vi.fn();
const mockInsertRef = vi.fn();
const mockToast = vi.fn();

vi.mock("@/hooks/use-toast", () => ({
  useToast: () => ({ toast: mockToast }),
}));

vi.mock("@/contexts/AuthContext", () => ({
  useAuth: () => ({
    user: {
      id: 1,
      organisationid: 35,
      organisationlocationid: 37,
      locationid: 37,
    },
  }),
}));

vi.mock("@/hooks/useOnboardingStatus", () => ({
  useOnboardingStatus: () => ({
    isComplete: true,
    hasCustomDomain: true,
    hasServices: true,
    hasWebsite: true,
    hasTiming: true,
    nextStep: null,
    refetch: vi.fn().mockResolvedValue({ data: { hasWebsite: true } }),
  }),
}));

vi.mock("@/contexts/OrgTemplateAssetsContext", () => ({
  useOrgTemplateAssets: () => ({ registerFileIds: vi.fn().mockResolvedValue(undefined) }),
}));

vi.mock("@/hooks/useOrganisationLocations", () => ({
  organisationLocationsQueryKey: (orgId: number, staffLocId: number) => ["org-locs", orgId, staffLocId],
  useOrganisationLocations: () => ({
    data: [
      { id: 37, organisationid: 35, name: "napz", city: "panruti", templateid: 191, customurl: "napz" },
    ],
  }),
}));

vi.mock("@/services/referencevalue.service", () => ({
  ReferenceValueService: class {
    select = mockSelectRef;
    save = mockUpdateRef;
    update = mockUpdateRef;
    insert = mockInsertRef;
  },
}));

vi.mock("@/services/siteDetails.service", () => ({
  SiteDetailsService: class {
    select = vi.fn().mockResolvedValue([
      {
        organisationdetail: { id: 35, name: "Appointza", notes: "" },
        locationdetail: { id: 37, name: "napz", images_json: "[]" },
        orgnaisatinservice: [],
        orgnaisatintimings: [],
      },
    ]);
  },
}));

vi.mock("@/services/event.service", () => ({
  EventService: class {
    select = vi.fn().mockResolvedValue([]);
  },
}));

vi.mock("@/services/organisationlocation.service", () => ({
  OrganisationLocationService: class {},
}));

vi.mock("@/components/templateBuilder/TemplateVariablesCopyDialog", () => ({
  default: () => <button type="button">Describe site</button>,
}));

let container: HTMLDivElement | null = null;
let root: Root | null = null;

afterEach(() => {
  vi.clearAllMocks();
  if (root) {
    act(() => root!.unmount());
    root = null;
  }
  if (container) {
    container.remove();
    container = null;
  }
});

describe("builderHelpers (QA Dec 29 r2 #1, #2, #9)", () => {
  it("opens custom HTML templates in HTML mode even if notes had stale builderVersion 2 JSON", () => {
    expect(
      shouldOpenInBlocksMode({
        notes: "",
        description: "<html><body><main class='custom-stay'>Green Stay</main></body></html>",
      }),
    ).toBe(false);

    expect(
      shouldOpenInBlocksMode({
        notes: JSON.stringify({ builderVersion: 2, pages: { home: { id: "home", name: "main", blocks: [] } } }),
        description: "<html><body><main class='custom-stay'>Green Stay</main></body></html>",
      }),
    ).toBe(false);

    expect(
      shouldOpenInBlocksMode({
        notes: JSON.stringify({ builderVersion: 2, pages: { home: { id: "home", name: "main", blocks: [] } } }),
        description: "<html><body><section class='az-hero'>Block hero</section></body></html>",
      }),
    ).toBe(true);
  });

  it("requires overwrite confirmation for published or assigned templates, not new drafts", () => {
    const locs = [{ id: 37, templateid: 191 }];
    expect(requiresOverwriteConfirmation({ templateId: 0, isActive: true, locations: locs })).toBe(false);
    expect(requiresOverwriteConfirmation({ templateId: 225, isActive: false, locations: locs })).toBe(false);
    expect(requiresOverwriteConfirmation({ templateId: 225, isActive: true, locations: locs })).toBe(true);
    expect(requiresOverwriteConfirmation({ templateId: 191, isActive: false, locations: locs })).toBe(true);
  });

  it("applies and updates theme override style block cleanly", () => {
    const html = "<html><head><title>Test</title></head><body><h1>Hi</h1></body></html>";
    const themed = applyThemeOverrideToHtml(html, TEMPLATE_THEME_PRESETS[1]);
    expect(themed).toContain('id="az-theme-override"');
    expect(themed).toContain(TEMPLATE_THEME_PRESETS[1].accent);
    const updated = applyThemeOverrideToHtml(themed, TEMPLATE_THEME_PRESETS[2]);
    expect(updated).toContain(TEMPLATE_THEME_PRESETS[2].accent);
    expect(updated).not.toContain(TEMPLATE_THEME_PRESETS[1].accent);
  });
});

describe("TemplateBuilder integration (QA Dec 29 r2 #1, #2, #9)", () => {
  it("loads saved custom HTML for templateId=225, shows Look controls on step 2, and opens Save step with confirmation on step 3 without throwing assignSucceeded", async () => {
    const savedHtml = "<!DOCTYPE html><html><body><section class='showcase-hero'><h1>Appointza Showcase Live</h1></section></body></html>";
    mockSelectRef.mockResolvedValue([
      {
        id: 225,
        displaytext: "appointza-showcase",
        identifier: "appointza_showcase",
        description: savedHtml,
        notes: JSON.stringify({ builderVersion: 3, mode: "ai-html" }),
        isactive: true,
        organizationid: 35,
        referencetypeid: 5,
      },
    ]);
    mockUpdateRef.mockResolvedValue({
      id: 225,
      displaytext: "appointza-showcase",
      description: savedHtml,
      isactive: true,
      organizationid: 35,
    });

    const queryClient = new QueryClient();
    container = document.createElement("div");
    document.body.appendChild(container);
    root = createRoot(container);

    await act(async () => {
      root!.render(
        <QueryClientProvider client={queryClient}>
          <MemoryRouter initialEntries={["/organization/template-builder?locationId=37&templateId=225"]}>
            <Routes>
              <Route path="/organization/template-builder" element={<TemplateBuilderInner />} />
            </Routes>
          </MemoryRouter>
        </QueryClientProvider>,
      );
    });

    await act(async () => {
      await new Promise((r) => setTimeout(r, 30));
    });

    const iframe = container.querySelector('iframe[title="Page preview"]') as HTMLIFrameElement | null;
    expect(iframe).not.toBeNull();
    expect(iframe!.getAttribute("srcdoc") || iframe!.srcdoc).toContain("Appointza Showcase Live");

    const lookBtn = Array.from(container.querySelectorAll("button")).find((b) =>
      b.textContent?.includes("2. Look"),
    );
    expect(lookBtn).toBeTruthy();
    await act(async () => {
      lookBtn!.click();
    });
    expect(container.textContent).toContain("Theme & Look");
    expect(container.textContent).toContain("Forest Stay");

    const saveStepBtn = Array.from(container.querySelectorAll("button")).find((b) =>
      b.textContent?.includes("3. Save"),
    );
    expect(saveStepBtn).toBeTruthy();
    await act(async () => {
      saveStepBtn!.click();
    });
    expect(mockUpdateRef).not.toHaveBeenCalled();
    expect(container.textContent).toContain("Save this template");

    const explicitSaveBtn = Array.from(container.querySelectorAll("button")).find((b) =>
      b.textContent?.trim() === "Save changes",
    );
    expect(explicitSaveBtn).toBeTruthy();
    await act(async () => {
      explicitSaveBtn!.click();
    });
    expect(mockUpdateRef).not.toHaveBeenCalled();
    expect(document.body.textContent).toContain("Overwrite published template?");

    const confirmBtn = Array.from(document.body.querySelectorAll("button")).find((b) =>
      b.textContent?.includes("Yes, save changes"),
    );
    expect(confirmBtn).toBeTruthy();
    await act(async () => {
      confirmBtn!.click();
      await new Promise((r) => setTimeout(r, 30));
    });

    expect(mockUpdateRef).toHaveBeenCalledTimes(1);
    const failedToasts = mockToast.mock.calls.filter((c) => c[0]?.title === "Save failed");
    expect(failedToasts).toHaveLength(0);
  });
});
