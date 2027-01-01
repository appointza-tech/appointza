/** Keep known test/demo rows out of public browse pages. Admin screens still show them. */

const HIDDEN_ORG_NAMES = new Set(["test1", "test2"]);
const HIDDEN_SERVICE_NAMES = new Set([
  "test1",
  "test2",
  "qa haircut",
  "online booking website",
  "event management",
  "stay management",
]);
const HIDDEN_CATEGORY_NAMES = new Set(["lead intelligence field"]);

export function isHiddenPublicOrganisation(name?: string | null, organisationId?: number | null): boolean {
  void organisationId;
  const text = (name || "").trim().toLowerCase();
  if (!text) return false;
  if (HIDDEN_ORG_NAMES.has(text)) return true;
  return /qa\s*test/.test(text);
}

export function isHiddenPublicService(name?: string | null, organisationName?: string | null): boolean {
  if (isHiddenPublicOrganisation(organisationName)) return true;
  const text = (name || "").trim().toLowerCase();
  if (!text) return false;
  if (HIDDEN_SERVICE_NAMES.has(text)) return true;
  return /^(test\s*\d*|qa[\s\-_]+)/.test(text);
}

export function isHiddenPublicCategory(name?: string | null): boolean {
  return HIDDEN_CATEGORY_NAMES.has((name || "").trim().toLowerCase());
}
