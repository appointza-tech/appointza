import { describe, it, expect, beforeEach, afterEach, vi } from "vitest";
import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { MemoryRouter } from "react-router-dom";
import Register from "./Register";
import { UsersService } from "@/services/users.service";
import { __resetAnalyticsForTest } from "@/lib/analytics";

vi.mock("@/components/auth/GoogleSignInButton", () => ({
  GoogleSignInButton: () => <button type="button">Continue with Google</button>,
}));

vi.mock("@/hooks/use-toast", () => ({
  useToast: () => ({ toast: vi.fn() }),
}));

function setInputValue(input: HTMLInputElement, value: string) {
  const nativeSetter = Object.getOwnPropertyDescriptor(
    window.HTMLInputElement.prototype,
    "value",
  )?.set;
  nativeSetter?.call(input, value);
  input.dispatchEvent(new Event("input", { bubbles: true }));
}

describe("Register analytics conversion guard", () => {
  let gtagMock: ReturnType<typeof vi.fn>;
  let container: HTMLDivElement | null = null;
  let root: Root | null = null;

  beforeEach(() => {
    __resetAnalyticsForTest();
    gtagMock = vi.fn(
      (_cmd: string, _name: string, params?: { event_callback?: () => void }) => {
        params?.event_callback?.();
      },
    );
    window.dataLayer = [];
    window.gtag = gtagMock;
    window.__APPOINTZA_GTM_LOADED__ = true;
    Object.defineProperty(window, "location", {
      configurable: true,
      value: {
        pathname: "/register",
        hostname: "appointza.com",
        search: "",
        hash: "",
        href: "https://appointza.com/register",
      },
    });
  });

  afterEach(() => {
    if (root) {
      act(() => {
        root?.unmount();
      });
      root = null;
    }
    if (container) {
      container.remove();
      container = null;
    }
  });

  it("fires signup_view on mount, never fires sign_up or ads_conversion_Sign_up_1 on page view or failed register, and fires both only on success", async () => {
    const registerSpy = vi.spyOn(UsersService.prototype, "register");

    container = document.createElement("div");
    document.body.appendChild(container);
    root = createRoot(container);

    act(() => {
      root!.render(
        <MemoryRouter initialEntries={["/register"]}>
          <Register />
        </MemoryRouter>,
      );
    });

    // Page view must fire signup_view, NEVER sign_up or ads_conversion_Sign_up_1
    expect(gtagMock).toHaveBeenCalledWith(
      "event",
      "signup_view",
      expect.objectContaining({ page_area: "auth" }),
    );
    expect(
      gtagMock.mock.calls.some(
        ([, name]) => name === "sign_up" || name === "ads_conversion_Sign_up_1",
      ),
    ).toBe(false);

    const nameInput = container.querySelector<HTMLInputElement>("#user-name");
    const mobileInput = container.querySelector<HTMLInputElement>("#user-mobile");
    const submitBtn = Array.from(container.querySelectorAll("button")).find((b) =>
      !/google/i.test(b.textContent || "") && /create account|continue/i.test(b.textContent || ""),
    );
    expect(nameInput).toBeTruthy();
    expect(mobileInput).toBeTruthy();
    expect(submitBtn).toBeTruthy();

    act(() => {
      setInputValue(nameInput!, "Test User");
      setInputValue(mobileInput!, "9876543210");
    });

    // signup_start should fire on first interaction
    expect(gtagMock).toHaveBeenCalledWith(
      "event",
      "signup_start",
      expect.objectContaining({ page_area: "auth" }),
    );

    // Case 1: register API fails -> signup_failed fires, sign_up & ads_conversion_Sign_up_1 do NOT
    registerSpy.mockRejectedValueOnce(new Error("Mobile already exists"));
    await act(async () => {
      submitBtn!.click();
      await Promise.resolve();
      await Promise.resolve();
    });

    expect(gtagMock).toHaveBeenCalledWith(
      "event",
      "signup_failed",
      expect.objectContaining({ step: "register_api" }),
    );
    expect(
      gtagMock.mock.calls.some(
        ([, name]) => name === "sign_up" || name === "ads_conversion_Sign_up_1",
      ),
    ).toBe(false);

    // Case 2: register API succeeds -> sign_up AND ads_conversion_Sign_up_1 fire
    registerSpy.mockResolvedValueOnce({} as never);
    await act(async () => {
      submitBtn!.click();
      await Promise.resolve();
      await Promise.resolve();
    });

    expect(gtagMock).toHaveBeenCalledWith(
      "event",
      "sign_up",
      expect.objectContaining({ method: "email", page_area: "auth" }),
    );
    expect(gtagMock).toHaveBeenCalledWith(
      "event",
      "ads_conversion_Sign_up_1",
      expect.objectContaining({ method: "email", page_area: "auth" }),
    );

    registerSpy.mockRestore();
  });
});
