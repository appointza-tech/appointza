/**
 * Utility functions for generating and normalizing URL slugs
 * Handles spaces, special characters, and Unicode characters
 */

/**
 * Converts a string to a URL-safe slug
 * Example: "Organization Name" => "organization-name"
 * Example: "São Paulo" => "sao-paulo"
 */
export const toSlug = (text: string): string => {
  if (!text) return '';

  let slug = text.toLowerCase();

  // Remove accents/diacritics
  slug = slug.normalize('NFD').replace(/[\u0300-\u036f]/g, '');

  // Replace spaces and underscores with hyphens
  slug = slug.replace(/[\s_]+/g, '-');

  // Remove all non-alphanumeric characters except hyphens
  slug = slug.replace(/[^a-z0-9\-]/g, '');

  // Replace multiple consecutive hyphens with a single hyphen
  slug = slug.replace(/-+/g, '-');

  // Trim hyphens from start and end
  slug = slug.replace(/^-+|-+$/g, '');

  return slug;
};

/**
 * Stored custom URL slug only — strips scheme, domain, and path.
 * Example: "http://awonderonesurprise.localhost:8083/path" → "awonderonesurprise"
 */
export function normalizeCustomUrlSlug(stored: string | null | undefined): string {
  const trimmed = (stored || "").trim();
  if (!trimmed) return "";

  const hostOnly = trimmed.replace(/^https?:\/\//i, "").split("/")[0];
  const slug = hostOnly.split(".")[0] || "";
  return slug
    .toLowerCase()
    .normalize("NFD")
    .replace(/[\u0300-\u036f]/g, "")
    .replace(/[^a-z0-9]/g, "");
}

