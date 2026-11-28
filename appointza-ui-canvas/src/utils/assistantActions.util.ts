import type { AssistantAction, AssistantChatResponse } from "@/models/assistant.model";

/** Normalize API action payloads (handles casing quirks). */
export function normalizeAssistantAction(raw: unknown): AssistantAction {
  const a = (raw ?? {}) as Record<string, unknown>;
  const type = String(a.type ?? a.Type ?? "").trim();
  const label = String(a.label ?? a.Label ?? "").trim();
  const confirmToken = String(a.confirmToken ?? a.ConfirmToken ?? "").trim() || undefined;
  const actionId = String(a.actionId ?? a.ActionId ?? "").trim() || undefined;
  const screenId = String(a.screenId ?? a.ScreenId ?? "").trim() || undefined;
  const route = String(a.route ?? a.Route ?? "").trim() || undefined;

  return {
    type,
    label: label || type || "Action",
    confirmToken,
    actionId,
    screenId,
    route,
  };
}

export function normalizeAssistantResponse(
  response: AssistantChatResponse,
): AssistantChatResponse {
  return {
    ...response,
    conversationId: String(
      (response as { conversationId?: string; ConversationId?: string }).conversationId ??
        (response as { ConversationId?: string }).ConversationId ??
        "",
    ),
    message: String(
      (response as { message?: string; Message?: string }).message ??
        (response as { Message?: string }).Message ??
        "",
    ),
    intent: String(
      (response as { intent?: string; Intent?: string }).intent ??
        (response as { Intent?: string }).Intent ??
        "ANSWER",
    ),
    actions: (response.actions ?? (response as { Actions?: unknown[] }).Actions ?? []).map(
      normalizeAssistantAction,
    ),
    suggestions:
      response.suggestions ??
      (response as { Suggestions?: string[] }).Suggestions ??
      [],
  };
}

export function isConfirmAction(action: AssistantAction): boolean {
  const type = (action.type || "").toUpperCase();
  return type === "CONFIRM" || /^confirm$/i.test(action.label || "");
}

export function isCancelAction(action: AssistantAction): boolean {
  const type = (action.type || "").toUpperCase();
  return type === "CANCEL" || /^cancel$/i.test(action.label || "");
}

export function isRaiseTicketAction(action: AssistantAction): boolean {
  const type = (action.type || "").toUpperCase();
  return type === "RAISE_TICKET";
}
