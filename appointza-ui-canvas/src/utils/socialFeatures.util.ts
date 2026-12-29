/**
 * Salespilot Social feature gate. Flip to true to restore Social accounts,
 * composer and calendar for business admins.
 */
export const SOCIAL_ACCOUNTS_ENABLED = false;

export function isDisabledSocialPath(path: string): boolean {
  if (SOCIAL_ACCOUNTS_ENABLED) return false;
  const p = path.split(/[?#]/)[0].toLowerCase();
  return p === "/organization/social" || p.startsWith("/organization/social/");
}
