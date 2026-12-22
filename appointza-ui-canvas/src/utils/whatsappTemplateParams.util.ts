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
}): LeadFieldBag {
  const name = (contact.name || "").trim();
  const owner = (contact.owner_name || "").trim();
  const business = (contact.business_name || "").trim();
  return {
    lead_name: name || owner || business,
    customer_name: owner || name || business,
    owner_name: owner,
    business_name: business,
    city: (contact.city || "").trim(),
    area: (contact.area || "").trim(),
    category: (contact.category || "").trim(),
    website: (contact.website || "").trim(),
    phone: (contact.mobile || contact.phone || "").trim(),
  };
}

const DEFAULT_FIELD_ORDER = [
  "lead_name",
  "owner_name",
  "business_name",
  "city",
  "phone",
  "area",
  "category",
  "website",
] as const;

/** Auto-fill body params from lead fields; empty slots get fallback. */
export function buildBodyParametersFromLead(
  placeholderIndexes: number[],
  lead: LeadFieldBag,
  fallbacks: Record<number, string> = {},
): string[] {
  return placeholderIndexes.map((n, i) => {
    const key = DEFAULT_FIELD_ORDER[Math.min(i, DEFAULT_FIELD_ORDER.length - 1)];
    const value = (lead[key] || "").trim();
    if (value) return value;
    const fb = (fallbacks[n] || "").trim();
    return fb || (n === 1 ? "there" : "your property");
  });
}

export function applyTemplatePreview(body: string, params: string[]): string {
  return (body || "").replace(/\{\{(\d+)\}\}/g, (_, raw) => {
    const n = Number(raw);
    const idx = n - 1;
    const v = params[idx];
    return v && v.trim() ? v : `{{${n}}}`;
  });
}
