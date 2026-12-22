/**
 * Ensure "View on map" links always open Google Maps — never a relative path on the app origin
 * (e.g. http://localhost:8083/maps/dir/...).
 */
export function normalizeGoogleMapsHref(input: {
  googlelocation?: string | null;
  geolocation_url?: string | null;
  latitude?: number | null;
  longitude?: number | null;
  addressline1?: string | null;
  addressline2?: string | null;
  city?: string | null;
  state?: string | null;
  country?: string | null;
  pincode?: string | null;
}): string {
  const lat = Number(input.latitude) || 0;
  const lng = Number(input.longitude) || 0;

  const candidates = [input.geolocation_url, input.googlelocation]
    .map((v) => (v ?? "").trim())
    .filter(Boolean);

  for (const raw of candidates) {
    const absolute = toAbsoluteGoogleMapsUrl(raw);
    if (absolute) return absolute;
  }

  if (lat !== 0 || lng !== 0) {
    return `https://www.google.com/maps?q=${lat},${lng}`;
  }

  const address = [
    input.addressline1,
    input.addressline2,
    input.city,
    input.state,
    input.pincode,
    input.country,
  ]
    .map((p) => (p ?? "").trim())
    .filter(Boolean)
    .join(", ");

  if (address) {
    return `https://www.google.com/maps/dir/?api=1&destination=${encodeURIComponent(address)}&travelmode=driving`;
  }

  return "";
}

function toAbsoluteGoogleMapsUrl(raw: string): string | null {
  const value = raw.trim();
  if (!value) return null;

  // Path-only Google Maps links (broken when used as <a href> on localhost / org sites).
  if (value.startsWith("/maps/") || value.startsWith("maps/")) {
    const path = value.startsWith("/") ? value : `/${value}`;
    return `https://www.google.com${path}`;
  }

  // Protocol-relative.
  if (value.startsWith("//")) {
    return `https:${value}`;
  }

  // Already absolute http(s).
  if (/^https?:\/\//i.test(value)) {
    try {
      const u = new URL(value);
      // If someone stored a full Google Maps URL, keep it.
      if (u.hostname.includes("google.") || u.hostname.includes("maps.app.goo.gl") || u.hostname === "goo.gl") {
        return value;
      }
      // Non-maps absolute URL — not useful as a map link.
      return null;
    } catch {
      return null;
    }
  }

  // Bare google host without scheme.
  if (/^(www\.)?google\.[^/]+\/maps/i.test(value) || /^maps\.app\.goo\.gl/i.test(value)) {
    return `https://${value}`;
  }

  // Plain address text — build a directions link.
  if (value.length >= 3 && !value.includes("://")) {
    return `https://www.google.com/maps/dir/?api=1&destination=${encodeURIComponent(value)}&travelmode=driving`;
  }

  return null;
}
