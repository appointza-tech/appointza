const URL_RE = /https?:\/\/[^\s]+/gi;

export function countGraphemes(text: string): number {
  if (!text) return 0;
  if (typeof Intl !== "undefined" && "Segmenter" in Intl) {
    const segmenter = new Intl.Segmenter(undefined, { granularity: "grapheme" });
    return Array.from(segmenter.segment(text)).length;
  }
  return Array.from(text).length;
}

export function insertBookingLink(caption: string, bookingUrl: string): string {
  const url = (bookingUrl || "").trim();
  if (!url) return caption;
  if ((caption || "").includes(url)) return caption;
  const base = (caption || "").trimEnd();
  return base ? `${base}\n${url}` : url;
}

export const NETWORK_LIMITS: Record<string, { max: number; mediaRequired?: boolean }> = {
  facebook_page: { max: 63206 },
  instagram: { max: 2200, mediaRequired: true },
  linkedin: { max: 3000 },
  threads: { max: 500 },
  bluesky: { max: 300 },
  x: { max: 280 },
};

export function captionIssue(network: string, caption: string, mediaCount: number): string | null {
  const limit = NETWORK_LIMITS[network];
  if (!limit) return null;
  const length = countGraphemes(caption || "");
  if (length > limit.max) return `${length} / ${limit.max} characters`;
  if (limit.mediaRequired && mediaCount <= 0) return "Instagram requires media";
  if (network === "instagram") {
    const tags = (caption.match(/#\w+/g) || []).length;
    if (tags > 30) return "Instagram allows at most 30 hashtags";
  }
  return null;
}

export function canStaffManageSocialAccounts(isStaff: boolean): boolean {
  return !isStaff;
}

export function customerBlockedFromSocial(userType: string | null | undefined, organisationId?: number): boolean {
  return userType !== "organization" && !(organisationId && organisationId > 0);
}

export { URL_RE };
