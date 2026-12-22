import { beforeEach, describe, expect, it, vi } from "vitest";

const { listeners, mockPushNotifications } = vi.hoisted(() => {
  const listeners = new Map<string, Array<(payload: unknown) => void>>();
  const mockPushNotifications = {
    requestPermissions: vi.fn(async () => ({ receive: "granted" })),
    checkPermissions: vi.fn(async () => ({ receive: "granted" })),
    addListener: vi.fn(async (event: string, cb: (payload: unknown) => void) => {
      const existing = listeners.get(event) ?? [];
      existing.push(cb);
      listeners.set(event, existing);
      return {
        remove: vi.fn(async () => {
          const list = listeners.get(event) ?? [];
          listeners.set(
            event,
            list.filter((fn) => fn !== cb),
          );
        }),
      };
    }),
    register: vi.fn(async () => {
      const callbacks = listeners.get("registration") ?? [];
      for (const cb of callbacks) {
        cb({ value: "native-fcm-token-123" });
      }
    }),
  };
  return { listeners, mockPushNotifications };
});

vi.mock("@capacitor/core", () => ({
  Capacitor: {
    getPlatform: () => "android",
    isNativePlatform: () => true,
  },
}));

vi.mock("@capacitor/push-notifications", () => ({
  PushNotifications: mockPushNotifications,
}));

vi.mock("@/config/firebase.config", () => ({
  initializeFirebase: vi.fn(),
  getFirebaseMessaging: vi.fn(() => null),
  getVapidKey: vi.fn(() => ""),
}));

import { pushNotificationService } from "@/services/pushnotification.service";

describe("pushNotificationService", () => {
  beforeEach(() => {
    listeners.clear();
    sessionStorage.clear();
    vi.clearAllMocks();
    (pushNotificationService as unknown as { isInitialized: boolean; fcmToken: string | null }).isInitialized = false;
    (pushNotificationService as unknown as { isInitialized: boolean; fcmToken: string | null }).fcmToken = null;
    pushNotificationService.clearSyncedToken();
  });

  it("attaches native registration listeners before calling PushNotifications.register()", async () => {
    const token = await pushNotificationService.initialize();

    expect(token).toBe("native-fcm-token-123");
    expect(mockPushNotifications.addListener).toHaveBeenCalledWith("registration", expect.any(Function));
    expect(mockPushNotifications.register).toHaveBeenCalledTimes(1);

    const addListenerOrder = mockPushNotifications.addListener.mock.invocationCallOrder[0];
    const registerOrder = mockPushNotifications.register.mock.invocationCallOrder[0];
    expect(addListenerOrder).toBeLessThan(registerOrder);
  });

  it("syncs token once per user until clearSyncedToken is called", async () => {
    const updateSpy = vi
      .spyOn(
        (pushNotificationService as unknown as {
          usersService: { UpdatePushToken: (...args: unknown[]) => Promise<boolean> };
        }).usersService,
        "UpdatePushToken",
      )
      .mockResolvedValue(true);

    await pushNotificationService.initialize();

    const first = await pushNotificationService.saveTokenToServer(99);
    const second = await pushNotificationService.saveTokenToServer(99);
    expect(first).toBe(true);
    expect(second).toBe(true);
    expect(updateSpy).toHaveBeenCalledTimes(1);
    expect(updateSpy).toHaveBeenCalledWith(99, "native-fcm-token-123", "android");

    pushNotificationService.clearSyncedToken(99);
    await pushNotificationService.saveTokenToServer(99);
    expect(updateSpy).toHaveBeenCalledTimes(2);
  });
});
