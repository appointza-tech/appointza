import { crmFeatures } from "@/utils/crmFeatures.util";

/** Trusted frontend screen map — never navigate to AI-invented routes. */
const ASSISTANT_SCREENS: Record<string, string> = {
  dashboard: "/organization/dashboard",
  bookings: "/organization/appointments",
  clients: "/organization/clients",
  services: "/organization/services",
  ...(crmFeatures.enabled
    ? { crm: "/organization/crm", leads: "/organization/leads" }
    : {}),
  reports: "/organization/reports",
  profile: "/organization/profile",
  staff: "/organization/staff",
  assets: "/organization/assets",
  hospitality: "/organization/hospitality",
  timing: "/organization/timing",
  templates: "/organization/templates",
  payments: "/organization/payment-settings",
  locations: "/organization/locations",
};

/** Map current URL path → screenId for assistant context. */
const ROUTE_TO_SCREEN: Array<{ prefix: string; screenId: string }> = [
  { prefix: "/organization/clients", screenId: "clients" },
  { prefix: "/organization/appointments", screenId: "bookings" },
  { prefix: "/organization/services", screenId: "services" },
  { prefix: "/organization/crm", screenId: "crm" },
  { prefix: "/organization/reports", screenId: "reports" },
  { prefix: "/organization/profile", screenId: "profile" },
  { prefix: "/organization/staff", screenId: "staff" },
  { prefix: "/organization/assets", screenId: "assets" },
  { prefix: "/organization/hospitality", screenId: "hospitality" },
  { prefix: "/organization/timing", screenId: "timing" },
  { prefix: "/organization/leads", screenId: "leads" },
  { prefix: "/organization/templates", screenId: "templates" },
  { prefix: "/organization/template-builder", screenId: "templates" },
  { prefix: "/organization/payment-settings", screenId: "payments" },
  { prefix: "/organization/locations", screenId: "locations" },
  { prefix: "/organization/dashboard", screenId: "dashboard" },
];

export function screenIdFromPath(pathname: string): string {
  const path = (pathname.split("?")[0] || "/").replace(/\/$/, "") || "/";
  const hit = ROUTE_TO_SCREEN.find(
    (r) => path === r.prefix || path.startsWith(`${r.prefix}/`),
  );
  return hit?.screenId ?? "unknown";
}

export function resolveAssistantRoute(screenId?: string, route?: string): string | null {
  if (screenId && ASSISTANT_SCREENS[screenId]) {
    return ASSISTANT_SCREENS[screenId];
  }
  if (route && Object.values(ASSISTANT_SCREENS).includes(route)) {
    return route;
  }
  return null;
}
