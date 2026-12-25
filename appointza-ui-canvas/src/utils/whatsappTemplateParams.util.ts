/** Parse {{1}}..{{n}} placeholders from template body/content text. */
export function collectTemplatePlaceholders(text: string): number[] {
  const found = new Set<number>();
  const re = /\{\{(\d+)\}\}/g;
  let m: RegExpExecArray | null;
  while ((m = re.exec(text || ""))) {
    const n = Number(m[1]);
    if (Number.isFinite(n) && n > 0) found.add(n);
  }
  return [...found].sort((a, b) => a - b);
}

export function extractTemplateBodyText(componentsJson: string, fallbackContent = ""): string {
  try {
    const comps = JSON.parse(componentsJson || "[]") as Array<{ type?: string; text?: string }>;
    const body = comps.find((c) => (c.type || "").toUpperCase() === "BODY");
    if (body?.text) return body.text;
  } catch {
    /* ignore */
  }
  return fallbackContent || "";
}

export type LeadFieldBag = Record<string, string>;

export function leadFieldsFromContact(contact: {
  name?: string | null;
  owner_name?: string | null;
  business_name?: string | null;
  city?: string | null;
  area?: string | null;
  category?: string | null;
  website?: string | null;
  mobile?: string | null;
  phone?: string | null;
  organisation_name?: string | null;
}): LeadFieldBag {
  const name = (contact.name || "").trim();
  const owner = (contact.owner_name || "").trim();
  const business = (contact.business_name || "").trim();
  return {
    lead_name: name || owner || business,
    customer_name: name || owner || business,
    owner_name: owner,
    business_name: business,
    city: (contact.city || "").trim(),
    area: (contact.area || "").trim(),
    category: (contact.category || "").trim(),
    website: (contact.website || "").trim(),
    phone: (contact.mobile || contact.phone || "").trim(),
    organisation_name: (contact.organisation_name || "").trim(),
  };
}

/** {{1}} contact name, {{2}} business / property name. */
export const DEFAULT_FIELD_ORDER = [
  "lead_name",
  "business_name",
  "city",
  "area",
  "phone",
  "owner_name",
  "category",
  "website",
] as const;

export function defaultFieldKeyForPlaceholder(index: number): string {
  return DEFAULT_FIELD_ORDER[Math.min(Math.max(index - 1, 0), DEFAULT_FIELD_ORDER.length - 1)];
}

function isStayOutreachBody(bodyText?: string): boolean {
  const body = bodyText || "";
  return /homestay|Google Maps|Appointza page|direct-booking|room photos|Tamil Nadu stays/i.test(body);
}

/** Use the saved template mapping; correct stay-outreach slots that point at the wrong CRM field. */
export function resolveLeadFieldKey(
  mappingKey: string | undefined,
  index: number,
  _category?: string,
  bodyText?: string,
): string {
  const key = (mappingKey || "").trim();
  const fallback = key || defaultFieldKeyForPlaceholder(index);
  if (!isStayOutreachBody(bodyText) || index <= 0) return fallback;

  const token = `{{${index}}}`;
  if (new RegExp(`stays in\\s*${token.replace(/[{}]/g, "\\$&")}`, "i").test(bodyText || "")) {
    return "city";
  }
  if (index === 1) return fallback;
  if (!key || key === "organisation_name" || key === "booking_datetime") return "business_name";
  return fallback;
}

export function parseTemplateMappingKeys(
  variableMappingsJson: string | undefined,
  placeholderIndexes: number[],
  category?: string,
  bodyText?: string,
): Record<number, string> {
  const keys: Record<number, string> = {};
  try {
    const rows = JSON.parse(variableMappingsJson || "[]") as Array<{
      index?: number;
      placeholder?: string;
      mapping_key?: string;
    }>;
    for (const row of Array.isArray(rows) ? rows : []) {
      const fromPlaceholder = Number(String(row.placeholder || "").replace(/\D/g, ""));
      const index = Number(row.index) > 0 ? Number(row.index) : fromPlaceholder;
      if (index > 0 && row.mapping_key) keys[index] = String(row.mapping_key);
    }
  } catch {
    /* ignore */
  }
  const resolved: Record<number, string> = {};
  for (const n of placeholderIndexes) {
    resolved[n] = resolveLeadFieldKey(keys[n], n, category, bodyText);
  }
  return resolved;
}

export function labelForLeadFieldKey(key: string): string {
  switch (key) {
    case "lead_name":
    case "customer_name":
      return "Contact name";
    case "business_name":
      return "Business name";
    case "owner_name":
      return "Owner name";
    case "city":
      return "City";
    case "area":
      return "Area";
    case "category":
      return "Category";
    case "website":
      return "Website";
    case "phone":
      return "Phone";
    case "booking_datetime":
      return "Booking date & time";
    case "service_name":
      return "Service name";
    case "event_name":
      return "Event name";
    case "booking_reference":
      return "Booking reference";
    default:
      return key || "Value";
  }
}

/** Auto-fill body params from lead fields; empty slots get fallback. */
export function buildBodyParametersFromLead(
  placeholderIndexes: number[],
  lead: LeadFieldBag,
  fallbacks: Record<number, string> = {},
  mappingKeys: Record<number, string> = {},
): string[] {
  return placeholderIndexes.map((n) => {
    const key = mappingKeys[n] || defaultFieldKeyForPlaceholder(n);
    const value = (lead[key] || "").trim();
    if (value) return value;
    const fb = (fallbacks[n] || "").trim();
    return fb || (n === 1 ? "there" : "your property");
  });
}

export function phoneDigitsMatch(a?: string | null, b?: string | null): boolean {
  const da = String(a || "").replace(/\D/g, "");
  const db = String(b || "").replace(/\D/g, "");
  if (!da || !db) return false;
  if (da === db) return true;
  const ta = da.slice(-10);
  const tb = db.slice(-10);
  return ta.length === 10 && ta === tb;
}

export function applyTemplatePreview(body: string, params: string[]): string {
  return (body || "").replace(/\{\{(\d+)\}\}/g, (_, raw) => {
    const n = Number(raw);
    const idx = n - 1;
    const v = params[idx];
    return v && v.trim() ? v : `{{${n}}}`;
  });
}

/** Fill leftover Meta placeholders using CRM lead fields (and defaults when a slot is empty). */
export function fillStoredTemplateText(
  text: string,
  lead: LeadFieldBag,
  mappingKeys: Record<number, string> = {},
): string {
  const raw = text || "";
  if (!/\{\{\d+\}\}/.test(raw)) return raw;
  const indexes = collectTemplatePlaceholders(raw);
  const values = buildBodyParametersFromLead(indexes, lead, {}, mappingKeys);
  const byIndex = new Map<number, string>();
  indexes.forEach((n, i) => byIndex.set(n, values[i] || ""));
  return raw.replace(/\{\{(\d+)\}\}/g, (_, digits) => {
    const n = Number(digits);
    const v = (byIndex.get(n) || "").trim();
    return v || `{{${n}}}`;
  });
}
