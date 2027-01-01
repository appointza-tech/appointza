/** Nearby places for stays, entered by the owner for one location. */
export const NEARBY_PLACE_CATEGORIES = [
  "attraction",
  "temple",
  "beach",
  "restaurant",
  "cafe",
  "shopping",
  "bus_stand",
  "railway_station",
  "airport",
  "hospital",
  "atm",
  "other",
] as const;

export type NearbyPlaceCategory = (typeof NEARBY_PLACE_CATEGORIES)[number];

export const NEARBY_PLACE_CATEGORY_LABELS: Record<NearbyPlaceCategory, string> = {
  attraction: "Attraction",
  temple: "Temple",
  beach: "Beach",
  restaurant: "Restaurant",
  cafe: "Cafe",
  shopping: "Shopping",
  bus_stand: "Bus stand",
  railway_station: "Railway station",
  airport: "Airport",
  hospital: "Hospital",
  atm: "ATM",
  other: "Other",
};

export function isNearbyPlaceCategory(value: unknown): value is NearbyPlaceCategory {
  return typeof value === "string" && (NEARBY_PLACE_CATEGORIES as readonly string[]).includes(value);
}

export function normalizeNearbyPlaceCategory(value: unknown): NearbyPlaceCategory {
  if (typeof value !== "string") return "other";
  const key = value.trim().toLowerCase().replace(/[\s-]+/g, "_");
  return isNearbyPlaceCategory(key) ? key : "other";
}

export type NearbyPlace = {
  id: number;
  organisationid: number;
  organisationlocationid: number;
  name: string;
  category: NearbyPlaceCategory;
  distance_text: string;
  distance_km: number | null;
  travel_time_text: string | null;
  note: string | null;
  image_url?: string | null;
  sort_order: number;
  is_visible: boolean;
  isactive: boolean;
};

export type PublicNearbyPlace = {
  id: number;
  name: string;
  category: NearbyPlaceCategory;
  distance_text: string;
  distance_km: number | null;
  travel_time_text: string | null;
  note: string | null;
  image_url?: string | null;
  sort_order: number;
};

export type NearbyPlaceSaveReq = {
  id: number;
  organisationlocationid: number;
  name: string;
  category: NearbyPlaceCategory;
  distance_text: string;
  distance_km: number | null;
  travel_time_text: string;
  note: string;
  image_url?: string;
  is_visible: boolean;
};

function readString(row: Record<string, unknown>, key: string): string {
  const value = row[key];
  if (typeof value === "string") return value;
  if (typeof value === "number") return String(value);
  return "";
}

function readOptionalString(row: Record<string, unknown>, key: string): string | null {
  const value = readString(row, key).trim();
  return value ? value : null;
}

function readNumber(row: Record<string, unknown>, key: string): number {
  const value = Number(row[key]);
  return Number.isFinite(value) ? value : 0;
}

function readOptionalNumber(row: Record<string, unknown>, key: string): number | null {
  const raw = row[key];
  if (raw == null || raw === "") return null;
  const value = Number(raw);
  return Number.isFinite(value) ? value : null;
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}

export function parsePublicNearbyPlace(value: unknown): PublicNearbyPlace | null {
  if (!isRecord(value)) return null;
  const name = readString(value, "name").trim();
  if (!name) return null;
  const distanceKm = readOptionalNumber(value, "distance_km");
  let distanceText = readString(value, "distance_text").trim();
  if (!distanceText && distanceKm != null) distanceText = `${distanceKm} km`;
  return {
    id: readNumber(value, "id"),
    name,
    category: normalizeNearbyPlaceCategory(value.category),
    distance_text: distanceText,
    distance_km: distanceKm,
    travel_time_text: readOptionalString(value, "travel_time_text"),
    note: readOptionalString(value, "note"),
    image_url: readOptionalString(value, "image_url"),
    sort_order: readNumber(value, "sort_order"),
  };
}

export function parseNearbyPlace(value: unknown): NearbyPlace | null {
  const base = parsePublicNearbyPlace(value);
  if (!base || !isRecord(value)) return null;
  return {
    ...base,
    organisationid: readNumber(value, "organisationid"),
    organisationlocationid: readNumber(value, "organisationlocationid"),
    is_visible: value.is_visible !== false,
    isactive: value.isactive !== false,
  };
}

export function parseNearbyPlaceList<T>(value: unknown, parse: (row: unknown) => T | null): T[] {
  if (!Array.isArray(value)) return [];
  return value.map(parse).filter((row): row is T => row != null);
}

/** Groups places by category, keeping the owner's order of first appearance. */
export function groupNearbyPlacesByCategory<T extends { category: NearbyPlaceCategory }>(
  places: T[],
): { category: NearbyPlaceCategory; label: string; items: T[] }[] {
  const groups: { category: NearbyPlaceCategory; label: string; items: T[] }[] = [];
  for (const place of places) {
    let group = groups.find((g) => g.category === place.category);
    if (!group) {
      group = { category: place.category, label: NEARBY_PLACE_CATEGORY_LABELS[place.category], items: [] };
      groups.push(group);
    }
    group.items.push(place);
  }
  return groups;
}
