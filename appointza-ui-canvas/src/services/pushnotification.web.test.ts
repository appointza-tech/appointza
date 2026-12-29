import { beforeEach, describe, expect, it, vi } from "vitest";

const { requestPermission, getTokenMock } = vi.hoisted(() => ({
  requestPermission: vi.fn(async () => "granted"),
  getTokenMock: vi.fn(async () => "web-fcm-token"),
}));

vi.mock("@capacitor/core", () => ({
  Capacitor: {
    getPlatform: () => "web",
    isNativePlatform: () => false,
  },
}));

vi.mock("@capacitor/push-notifications", () => ({
  PushNotifications: {},
}));

vi.mock("@/config/firebase.config", () => ({
  initializeFirebase: vi.fn(),
  getFirebaseMessaging: vi.fn(() => ({})),
  getVapidKey: vi.fn(() => "B".repeat(87)),
}));

vi.mock("firebase/messaging", () => ({
  getToken: getTokenMock,
}));

import { pushNotificationService } from "@/services/pushnotification.service";

type Svc = { isInitialized: boolean; fcmToken: string | null; initPromise: Promise<string | null> | null };

function setPermission(value: NotificationPermission) {
  Object.defineProperty(window, "Notification", {
    configurable: true,
    writable: true,
    value: { permission: value, requestPermission },
  });
}

describe("pushNotificationService web permission", () => {
  const register = vi.fn();

  beforeEach(() => {
    vi.clearAllMocks();
    requestPermission.mockImplementation(async () => {
      (window.Notification as unknown as { permission: string }).permission = "granted";
      return "granted";
    });
    const registration = { active: {}, installing: null, waiting: null };
    register.mockResolvedValue(registration);
    Object.defineProperty(navigator, "serviceWorker", {
      configurable: true,
      value: { register, ready: Promise.resolve(registration) },
    });
    const svc = pushNotificationService as unknown as Svc;
    svc.isInitialized = false;
    svc.fcmToken = null;
    svc.initPromise = null;
  });

  it("does not ask for permission on a silent (page load) initialize", async () => {
    setPermission("default");

    const token = await pushNotificationService.initialize();

    expect(token).toBeNull();
    expect(requestPermission).not.toHaveBeenCalled();
    expect(getTokenMock).not.toHaveBeenCalled();
  });

  it("asks for permission when the user presses Enable, then gets the token", async () => {
    setPermission("default");

    const token = await pushNotificationService.initialize({ requestPermission: true });

    expect(requestPermission).toHaveBeenCalledTimes(1);
    expect(token).toBe("web-fcm-token");
    expect(getTokenMock).toHaveBeenCalledWith(
      expect.anything(),
      expect.objectContaining({ serviceWorkerRegistration: expect.objectContaining({ active: {} }) }),
    );
  });

  it("uses an already granted permission without prompting again", async () => {
    setPermission("granted");

    const token = await pushNotificationService.initialize();

    expect(requestPermission).not.toHaveBeenCalled();
    expect(token).toBe("web-fcm-token");
  });

  it("Enable pressed while a silent attempt is running still prompts afterwards", async () => {
    setPermission("default");

    const silent = pushNotificationService.initialize();
    const enable = pushNotificationService.initialize({ requestPermission: true });
    await silent;
    const token = await enable;

    expect(requestPermission).toHaveBeenCalledTimes(1);
    expect(token).toBe("web-fcm-token");
  });
});
