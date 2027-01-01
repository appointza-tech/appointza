import type { ReferenceValue } from "@/models/referencevalue.model";
import type { OrganisationLocation } from "@/models/organisationlocation.model";

export interface TemplateThemePreset {
  id: string;
  label: string;
  accent: string;
  surface: string;
  ink: string;
  fontFamily: string;
}

export const TEMPLATE_THEME_PRESETS: TemplateThemePreset[] = [
  {
    id: "classic-navy",
    label: "Classic Navy",
    accent: "#1e3a8a",
    surface: "#ffffff",
    ink: "#0f172a",
    fontFamily: "'Inter', system-ui, -apple-system, sans-serif",
  },
  {
    id: "forest-stay",
    label: "Forest Stay",
    accent: "#1b4332",
    surface: "#faf8f5",
    ink: "#1c2b22",
    fontFamily: "'Plus Jakarta Sans', system-ui, sans-serif",
  },
  {
    id: "warm-terracotta",
    label: "Warm Terracotta",
    accent: "#c2410c",
    surface: "#fffaf5",
    ink: "#292524",
    fontFamily: "'DM Sans', system-ui, sans-serif",
  },
  {
    id: "ocean-teal",
    label: "Ocean Teal",
    accent: "#0f766e",
    surface: "#f8fafc",
    ink: "#0f172a",
    fontFamily: "'Inter', system-ui, sans-serif",
  },
  {
    id: "editorial-slate",
    label: "Editorial Slate",
    accent: "#334155",
    surface: "#ffffff",
    ink: "#0f172a",
    fontFamily: "Georgia, 'Times New Roman', serif",
  },
];

export function notesHasBlocksProject(notes: string | null | undefined): boolean {
  if (!notes?.trim()) return false;
  try {
    const parsed = JSON.parse(notes) as { builderVersion?: number; pages?: unknown };
    return parsed?.builderVersion === 2 && !!parsed.pages;
  } catch {
    return false;
  }
}

export function shouldOpenInBlocksMode(row: Pick<ReferenceValue, "notes" | "description">): boolean {
  if (!notesHasBlocksProject(row.notes)) {
    return false;
  }
  const desc = (row.description || "").trim();
  if (!desc) {
    return true;
  }
  return /\baz-(?:hero|section|wrap|grid|card|btn|nav|footer)\b/i.test(desc);
}

export function requiresOverwriteConfirmation(params: {
  templateId: number;
  isActive: boolean;
  locations: Pick<OrganisationLocation, "id" | "templateid">[];
}): boolean {
  if (params.templateId <= 0) return false;
  const assignedToAnyLocation = params.locations.some(
    (loc) => Number(loc.templateid) === Number(params.templateId),
  );
  return assignedToAnyLocation || params.isActive;
}

export function applyThemeOverrideToHtml(html: string, preset: TemplateThemePreset): string {
  const styleBlock =
    '<style id="az-theme-override">' +
    ":root { --az-accent: " + preset.accent + "; --az-surface: " + preset.surface + "; --az-ink: " + preset.ink + "; }" +
    "body { font-family: " + preset.fontFamily + "; background-color: " + preset.surface + "; color: " + preset.ink + "; }" +
    ".az-btn, .az-btn-primary { background-color: " + preset.accent + " !important; border-color: " + preset.accent + " !important; }" +
    "</style>";

  const existingRe = /<style\b[^>]*id=["']az-theme-override["'][^>]*>[\s\S]*?<\/style>/i;
  if (existingRe.test(html)) {
    return html.replace(existingRe, styleBlock);
  }
  const headEnd = html.toLowerCase().lastIndexOf("</head>");
  if (headEnd >= 0) {
    return html.slice(0, headEnd) + styleBlock + html.slice(headEnd);
  }
  return styleBlock + html;
}
