import { describe, expect, it } from "vitest";
import {
  isCancelAction,
  isConfirmAction,
  isRaiseTicketAction,
  normalizeAssistantResponse,
} from "@/utils/assistantActions.util";
import { resolveAssistantRoute, screenIdFromPath } from "@/utils/assistantScreens";

describe("Assistant actions & screen resolution", () => {
  it("recognizes RAISE_TICKET, CONFIRM, and CANCEL actions", () => {
    expect(isRaiseTicketAction({ type: "RAISE_TICKET", label: "Didn't help? Raise ticket" })).toBe(true);
    expect(isRaiseTicketAction({ type: "NAVIGATE", label: "Open CRM" })).toBe(false);
    expect(isConfirmAction({ type: "CONFIRM", label: "Confirm", confirmToken: "tok" })).toBe(true);
    expect(isCancelAction({ type: "CANCEL", label: "Cancel" })).toBe(true);
  });

  it("normalizes PascalCase backend responses including RAISE_TICKET actions", () => {
    const normalized = normalizeAssistantResponse({
      ConversationId: "conv-1",
      Message: "Try opening Payment Settings.",
      Intent: "GUIDE",
      Actions: [
        { Type: "NAVIGATE", ScreenId: "payments", Label: "Open Payment Settings" },
        { Type: "RAISE_TICKET", ActionId: "Payments / Billing", Label: "Didn't help? Raise ticket" },
      ],
      Suggestions: ["Raise a support ticket"],
    } as never);

    expect(normalized.conversationId).toBe("conv-1");
    expect(normalized.actions).toHaveLength(2);
    expect(isRaiseTicketAction(normalized.actions[1])).toBe(true);
    expect(normalized.actions[1].actionId).toBe("Payments / Billing");
  });

  it("resolves templates, payments, and locations screens safely", () => {
    expect(resolveAssistantRoute("templates")).toBe("/organization/templates");
    expect(resolveAssistantRoute("payments")).toBe("/organization/payment-settings");
    expect(resolveAssistantRoute("locations")).toBe("/organization/locations");
    expect(screenIdFromPath("/organization/template-builder")).toBe("templates");
    expect(screenIdFromPath("/organization/payment-settings")).toBe("payments");
  });
});
