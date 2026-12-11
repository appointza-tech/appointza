/** Human-readable labels for backend enum / snake_case / kebab-case codes. */

const KNOWN_ENUM_LABELS: Record<string, string> = {
  salon: "Salon",
  spa: "Spa",
  clinic: "Clinic",
  gym: "Gym",
  hospitality: "Hospitality",
  resort: "Resort",
  hotel: "Hotel",
  event: "Event",
  events: "Events",
  service: "Service",
  services: "Services",
  room: "Room",
  rooms: "Rooms",
  single: "Single",
  double: "Double",
  twin: "Twin",
  triple: "Triple",
  quad: "Quad",
  suite: "Suite",
  deluxe: "Deluxe",
  family: "Family",
  dorm: "Dorm",
  dormitory: "Dormitory",
};

function titleCaseWords(value: string): string {
  return value
    .split(/[\s_-]+/)
    .filter(Boolean)
    .map((part) => part.charAt(0).toUpperCase() + part.slice(1).toLowerCase())
    .join(" ");
}

/** Title-case fallback for raw enum codes (e.g. `deluxe_suite` → `Deluxe Suite`). */
export function enumLabel(value: string | null | undefined, fallback = "—"): string {
  const raw = String(value ?? "").trim();
  if (!raw) return fallback;
  const key = raw.toLowerCase().replace(/\s+/g, "_");
  if (KNOWN_ENUM_LABELS[key]) return KNOWN_ENUM_LABELS[key];
  if (KNOWN_ENUM_LABELS[raw.toLowerCase()]) return KNOWN_ENUM_LABELS[raw.toLowerCase()];
  return titleCaseWords(raw.replace(/([a-z])([A-Z])/g, "$1 $2"));
}
