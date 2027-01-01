import type { TemplateBuilderBlock, TemplateBuilderPage } from "@/types/templateBuilder.types";
import { getDefaultBlockData } from "./defaults";

export type AiSiteChip =
  | "rooms"
  | "gallery"
  | "colours"
  | "maps"
  | "packages"
  | "events";

const COLOUR_PALETTES: Array<{ primary: string; accent: string }> = [
  { primary: "#2563eb", accent: "#4f46e5" }, // Classic blue / indigo
  { primary: "#e11d48", accent: "#fb7185" }, // Warm coral / rose
  { primary: "#059669", accent: "#0d9488" }, // Nature emerald / teal
  { primary: "#b45309", accent: "#d97706" }, // Earthy amber / resort gold
  { primary: "#7c3aed", accent: "#a855f7" }, // Studio plum / violet
];

const CHIP_BLOCKS: Record<AiSiteChip, string[]> = {
  rooms: ["appointza-rooms", "appointza-hospitality-packages", "appointza-hospitality-policies"],
  gallery: ["appointza-location-images"],
  colours: [],
  maps: ["appointza-location"],
  packages: ["appointza-hospitality-packages"],
  events: ["appointza-events"],
};

/**
 * Full live-data section order. Every `appointza-*` block wraps itself in `{{#has...}}`
 * / `{{#coordinates}}` / `{{#googlemaps}}`, so sections with 0 data render nothing at runtime.
 */
const FULL_SECTION_ORDER: string[] = [
  "hero",
  "about",
  "appointza-services",
  "appointza-rooms",
  "appointza-events",
  "appointza-hospitality-packages",
  "appointza-guest-services",
  "appointza-food-menu",
  "appointza-facilities",
  "appointza-timings",
  "appointza-hospitality-policies",
  "appointza-nearby-places",
  "appointza-location-images",
  "appointza-location-videos",
  "appointza-reviews",
  "form",
  "appointza-location",
  "footer",
];

function resolvePalette(theme?: string, useAlt?: boolean) {
  const lower = (theme || "").toLowerCase();
  if (/coral|rose|warm|spa|salon|pink/.test(lower)) return COLOUR_PALETTES[1];
  if (/green|nature|emerald|resort|eco|forest|teal/.test(lower)) return COLOUR_PALETTES[2];
  if (/gold|amber|luxury|brown|earth/.test(lower)) return COLOUR_PALETTES[3];
  if (/purple|violet|plum/.test(lower)) return COLOUR_PALETTES[4];
  return useAlt ? COLOUR_PALETTES[2] : COLOUR_PALETTES[0];
}

function ensureBlock(blocks: TemplateBuilderBlock[], type: string, seed: number) {
  if (blocks.some((b) => b.type === type)) return;
  blocks.push({
    id: `${type}-${seed}`,
    type,
    data: { ...getDefaultBlockData(type) },
    visible: true,
  });
}

/** Build a live-data block page including ALL sections (empty sections auto-hide via Mustache). */
export function generateSitePageFromDescription(
  description: string,
  chips: AiSiteChip[] = [],
  options?: { organisationName?: string; theme?: string },
): TemplateBuilderPage {
  const seed = Date.now();
  const blocks: TemplateBuilderBlock[] = FULL_SECTION_ORDER.map((type, idx) => ({
    id: `${type}-${seed + idx}`,
    type,
    data: { ...getDefaultBlockData(type) },
    visible: true,
  }));

  const about = blocks.find((b) => b.type === "about");
  if (about && description.trim()) {
    about.data = {
      ...about.data,
      content: description.trim(),
      title: options?.organisationName ? `About ${options.organisationName}` : "About us",
    };
  }

  const hero = blocks.find((b) => b.type.startsWith("hero"));
  if (hero && options?.theme?.trim()) {
    hero.data = {
      ...hero.data,
      subtitle: options.theme.trim(),
    };
  }

  const themeColors = resolvePalette(options?.theme, chips.includes("colours"));

  return {
    id: "home",
    name: options?.organisationName ? `${options.organisationName} site` : "Booking page",
    blocks,
    themeColors,
  };
}

export function applyChipToPage(page: TemplateBuilderPage, chip: AiSiteChip): TemplateBuilderPage {
  if (chip === "colours") {
    const currentIndex = COLOUR_PALETTES.findIndex(
      (p) => p.primary === page.themeColors?.primary,
    );
    const nextPalette = COLOUR_PALETTES[(currentIndex + 1) % COLOUR_PALETTES.length];
    return {
      ...page,
      themeColors: nextPalette,
      blocks: page.blocks.map((block) =>
        block.type.startsWith("hero")
          ? {
              ...block,
              data: {
                ...block.data,
                variant: Number(block.data?.variant || 1) === 1 ? 2 : 1,
              },
            }
          : block,
      ),
    };
  }
  const next = [...page.blocks];
  const seed = Date.now();
  for (const type of CHIP_BLOCKS[chip] || []) {
    ensureBlock(next, type, seed + type.length);
  }
  if (chip === "gallery") {
    ensureBlock(next, "appointza-location-images", seed + 99);
  }
  return { ...page, blocks: next };
}

export function clonePageSnapshot(page: TemplateBuilderPage): TemplateBuilderPage {
  return JSON.parse(JSON.stringify(page)) as TemplateBuilderPage;
}

export const AI_SITE_CHIPS: Array<{ id: AiSiteChip; label: string }> = [
  { id: "rooms", label: "Add rooms section" },
  { id: "gallery", label: "Add gallery" },
  { id: "colours", label: "Change colours" },
  { id: "maps", label: "Add Google Maps" },
  { id: "packages", label: "Add packages" },
  { id: "events", label: "Add events" },
];

;
