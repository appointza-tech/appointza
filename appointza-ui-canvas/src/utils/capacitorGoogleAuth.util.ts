import { Capacitor, registerPlugin } from "@capacitor/core";
import { GOOGLE_WEB_CLIENT_ID } from "@/config/google";

export interface NativeGoogleUserInfo {
  email: string;
  name: string;
  given_name?: string;
  picture?: string;
}

export interface NativeGoogleSignInResult {
  idToken: string;
  userInfo: NativeGoogleUserInfo;
}

interface AppointzaGoogleAuthPlugin {
  initialize(options?: { clientId?: string; scopes?: string[] }): Promise<void>;
  signIn(): Promise<{
    idToken?: string;
    email?: string;
    name?: string;
    givenName?: string;
    imageUrl?: string;
    authentication?: { idToken?: string };
  }>;
  signOut(): Promise<void>;
}

const AppointzaGoogleAuth = registerPlugin<AppointzaGoogleAuthPlugin>("AppointzaGoogleAuth");

/** Decode JWT payload safely with UTF-8 support for non-ASCII Google display names. */
export function decodeGoogleJwtPayload(token: string): Record<string, unknown> {
  const parts = token.split(".");
  if (parts.length < 2) {
    throw new Error("Invalid Google ID token.");
  }
  const base64Url = parts[1];
  const base64 = base64Url.replace(/-/g, "+").replace(/_/g, "/");
  const padded = base64 + "=".repeat((4 - (base64.length % 4)) % 4);
  const binary = atob(padded);
  const bytes = Uint8Array.from(binary, (c) => c.charCodeAt(0));
  const jsonPayload = new TextDecoder().decode(bytes);
  return JSON.parse(jsonPayload) as Record<string, unknown>;
}

function extractErrorCode(error: unknown): string {
  if (!error || typeof error !== "object") return "";
  const err = error as { code?: unknown; message?: unknown };
  if (err.code !== undefined && err.code !== null) {
    return String(err.code).trim();
  }
  const msg = typeof err.message === "string" ? err.message : "";
  const match = msg.match(/\(code\s+(\d+)\)/i);
  return match ? match[1] : "";
}

export function formatNativeGoogleAuthError(error: unknown): string {
  const code = extractErrorCode(error);
  switch (code) {
    case "10":
      return "Google Sign-In configuration error (code 10 / DEVELOPER_ERROR). Ensure the app signing SHA-1 for com.appointza is registered in Firebase / Google Cloud OAuth.";
    case "12501":
      return "Google Sign-In was cancelled.";
    case "12500":
      return "Google Sign-In failed (code 12500). Check Google Play Services and the Google Cloud OAuth consent screen.";
    case "7":
      return "Network error during Google Sign-In. Check your internet connection and try again.";
    default: {
      if (error instanceof Error && error.message) return error.message;
      const err = error as { message?: unknown };
      if (typeof err?.message === "string" && err.message) return err.message;
      return "Could not complete Google Sign-In.";
    }
  }
}

export async function initializeNativeGoogleAuth(): Promise<void> {
  if (!Capacitor.isNativePlatform()) return;

  if (Capacitor.getPlatform() === "android") {
    await AppointzaGoogleAuth.initialize({
      clientId: GOOGLE_WEB_CLIENT_ID,
      scopes: ["profile", "email"],
    });
    return;
  }

  const { GoogleAuth } = await import("@codetrix-studio/capacitor-google-auth");
  await GoogleAuth.initialize({
    clientId: GOOGLE_WEB_CLIENT_ID,
    scopes: ["profile", "email"],
    grantOfflineAccess: false,
  });
}

export async function signInNativeGoogle(): Promise<NativeGoogleSignInResult> {
  try {
    await initializeNativeGoogleAuth();

    const user =
      Capacitor.getPlatform() === "android"
        ? await AppointzaGoogleAuth.signIn()
        : await (await import("@codetrix-studio/capacitor-google-auth")).GoogleAuth.signIn();

    const idToken = user?.authentication?.idToken || (user as { idToken?: string })?.idToken || "";
    if (!idToken) {
      throw new Error(
        "Google did not return an ID token. Check Android OAuth SHA-1 and Web client ID.",
      );
    }

    let claims: Record<string, unknown> = {};
    try {
      claims = decodeGoogleJwtPayload(idToken);
    } catch {
      claims = {};
    }

    const email = (user?.email || (typeof claims.email === "string" ? claims.email : "")).trim();
    const name = (
      user?.name ||
      (typeof claims.name === "string" ? claims.name : "") ||
      email.split("@")[0] ||
      ""
    ).trim();
    const givenName = (
      user?.givenName ||
      (typeof claims.given_name === "string" ? claims.given_name : "") ||
      ""
    ).trim();
    const picture = (
      user?.imageUrl ||
      (typeof claims.picture === "string" ? claims.picture : "") ||
      ""
    ).trim();

    if (!email) {
      throw new Error("Google did not return an email address.");
    }

    return {
      idToken,
      userInfo: {
        email,
        name,
        given_name: givenName || undefined,
        picture: picture || undefined,
      },
    };
  } catch (error) {
    throw new Error(formatNativeGoogleAuthError(error));
  }
}
