/**
 * CRM feature gates — hide unfinished surfaces from org menus/routes.
 * Flip to true when the feature ships.
 */
export const crmFeatures = {
  /** Sales pipeline board (Coming Soon). */
  pipeline: false,
  /** Tasks & follow-ups (Coming Soon). */
  tasks: false,
  /** CRM hub dashboard — prefer redirect to leads. */
  dashboard: false,
  /**
   * Google Places "Find businesses" discovery.
   * When false, only super-admins see it in CRM nav/search.
   */
  businessDiscovery: false,
} as const;

export type CrmNavLinkLike = { to: string };

/** Paths that should not appear for normal org users when the matching flag is off. */
export function isCrmNavPathVisible(
  path: string,
  opts: { isSuperAdmin?: boolean } = {},
): boolean {
  const p = path.replace(/\/+$/, "") || "/";
  if (!crmFeatures.dashboard && (p === "/organization/crm" || p === "/organization/crm/")) {
    return false;
  }
  if (!crmFeatures.pipeline && p.startsWith("/organization/crm/pipeline")) return false;
  if (!crmFeatures.tasks && p.startsWith("/organization/crm/tasks")) return false;
  if (
    !crmFeatures.businessDiscovery &&
    p.startsWith("/organization/crm/business-profile") &&
    !opts.isSuperAdmin
  ) {
    return false;
  }
  return true;
}

export function filterCrmNavLinks<T extends CrmNavLinkLike>(
  links: readonly T[],
  opts: { isSuperAdmin?: boolean } = {},
): T[] {
  return links.filter((link) => isCrmNavPathVisible(link.to, opts));
}
