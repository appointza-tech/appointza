import { beforeEach, describe, expect, it, vi } from "vitest";

const { mockPlugin } = vi.hoisted(() => ({
  mockPlugin: {
    initialize: vi.fn(async () => undefined),
    signIn: vi.fn(async () => ({
      idToken: "header.eyJlbWFpbCI6ImFsaWNlQGV4YW1wbGUuY29tIn0.sig",
      authentication: { idToken: "header.eyJlbWFpbCI6ImFsaWNlQGV4YW1wbGUuY29tIn0.sig" },
      email: "alice@example.com",
      name: "Alice",
      givenName: "Alice",
      imageUrl: "https://example.com/a.png",
    })),
    signOut: vi.fn(async () => undefined),
  },
}));

vi.mock("@capacitor/core", () => ({
  Capacitor: {
    isNativePlatform: () => true,
    getPlatform: () => "android",
  },
  registerPlugin: () => mockPlugin,
}));

import {
  decodeGoogleJwtPayload,
  formatNativeGoogleAuthError,
  signInNativeGoogle,
} from "@/utils/capacitorGoogleAuth.util";
import { GOOGLE_WEB_CLIENT_ID } from "@/config/google";

describe("capacitorGoogleAuth.util", () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it("initializes AppointzaGoogleAuth with Web client ID and returns idToken + userInfo", async () => {
    const res = await signInNativeGoogle();

    expect(mockPlugin.initialize).toHaveBeenCalledWith({
      clientId: GOOGLE_WEB_CLIENT_ID,
      scopes: ["profile", "email"],
    });
    expect(mockPlugin.signIn).toHaveBeenCalledTimes(1);
    expect(res.idToken).toBe("header.eyJlbWFpbCI6ImFsaWNlQGV4YW1wbGUuY29tIn0.sig");
    expect(res.userInfo).toEqual({
      email: "alice@example.com",
      name: "Alice",
      given_name: "Alice",
      picture: "https://example.com/a.png",
    });
  });

  it("decodes UTF-8 non-ASCII JWT payloads", () => {
    const payloadJson = JSON.stringify({ email: "user@example.com", name: "José Álvares" });
    const b64 = Buffer.from(payloadJson, "utf8")
      .toString("base64")
      .replace(/\+/g, "-")
      .replace(/\//g, "_")
      .replace(/=+$/g, "");
    const claims = decodeGoogleJwtPayload(`hdr.${b64}.sig`);
    expect(claims.email).toBe("user@example.com");
    expect(claims.name).toBe("José Álvares");
  });

  it("maps Android ApiException status codes into clear messages", () => {
    expect(formatNativeGoogleAuthError({ code: "10", message: "Something went wrong" })).toContain(
      "DEVELOPER_ERROR",
    );
    expect(formatNativeGoogleAuthError({ code: "12501" })).toContain("cancelled");
  });
});
