/**
 * Auth is stored in localStorage (host-scoped). Org sites run on
 * `{slug}.appointza.com`, so they cannot see `appointza.com` localStorage.
 * Mirror a slim auth payload in a cookie on `.appointza.com` so both hosts share a session.
 */

const AUTH_COOKIE_NAME = "appointza_auth_v1";

type AuthSnapshot = {
  auth_token?: string;
  refresh_token?: string;
  user_type?: string;
  user_context?: string;
};

function canUseParentCookie(hostname: string = window.location.hostname): boolean {
  const host = hostname.toLowerCase();
  return host === "appointza.com" || host.endsWith(".appointza.com");
}

function readCookie(name: string): string | null {
  if (typeof document === "undefined") return null;
  const prefix = `${encodeURIComponent(name)}=`;
  const parts = document.cookie.split("; ");
  for (const part of parts) {
    if (part.startsWith(prefix)) {
      try {
        return decodeURIComponent(part.slice(prefix.length));
      } catch {
        return part.slice(prefix.length);
      }
    }
  }
  return null;
}

function writeSnapshotToLocalStorage(snap: AuthSnapshot): void {
  if (snap.auth_token) localStorage.setItem("auth_token", snap.auth_token);
  if (snap.refresh_token) localStorage.setItem("refresh_token", snap.refresh_token);
  if (snap.user_type) localStorage.setItem("user_type", snap.user_type);
  if (snap.user_context) localStorage.setItem("user_context", snap.user_context);
}

function decodeSnapshot(raw: string): AuthSnapshot | null {
  try {
    const json = decodeURIComponent(escape(atob(raw)));
    const parsed = JSON.parse(json) as AuthSnapshot;
    if (!parsed || typeof parsed !== "object") return null;
    return parsed;
  } catch {
    return null;
  }
}

/** If this host has no token, hydrate from the shared `.appointza.com` cookie. */
export function hydrateAuthFromSharedCookie(): boolean {
  if (typeof window === "undefined" || !canUseParentCookie()) return false;
  if (localStorage.getItem("auth_token") && localStorage.getItem("user_context")) {
    return false;
  }

  const raw = readCookie(AUTH_COOKIE_NAME);
  if (!raw) return false;
  const snap = decodeSnapshot(raw);
  if (!snap?.auth_token || !snap.user_context) return false;

  writeSnapshotToLocalStorage(snap);
  return true;
}
