import { useCallback, useEffect, useRef, useState } from "react";
import { createPortal } from "react-dom";
import { useLocation, useNavigate } from "react-router-dom";
import { Bot, LifeBuoy, Loader2, Send, X } from "lucide-react";
import {
  ASSISTANT_PANEL_WIDTH,
  updateAssistantPanel,
  useAssistantPanel,
} from "./assistantPanel";
import { Button } from "@/components/ui/button";
import { cn } from "@/lib/utils";
import { trackBusinessActivated } from "@/lib/analytics";
import { assistantService } from "@/services/assistant.service";
import { supportTicketService } from "@/services/supportTicket.service";
import { SUPPORT_TICKET_MODULES } from "@/models/supportTicket.model";
import type { AssistantAction, ChatBubble } from "@/models/assistant.model";
import { resolveAssistantRoute, screenIdFromPath } from "@/utils/assistantScreens";
import { crmFeatures } from "@/utils/crmFeatures.util";
import { getApiErrorMessage } from "@/utils/apiError.util";
import {
  isCancelAction,
  isConfirmAction,
  isRaiseTicketAction,
  normalizeAssistantResponse,
} from "@/utils/assistantActions.util";

const STORAGE_KEY = "appointza_assistant_conversation_id";

type TicketStep = null | "module" | "what_tried" | "details";

type TicketDraft = {
  module: string;
  what_tried: string;
  details: string;
};

const DEFAULT_SUGGESTIONS = [
  ...(crmFeatures.enabled ? ["How do I connect WhatsApp?"] : ["How do I add staff?"]),
  "How do I set business hours?",
  "Available rooms tomorrow",
  "Raise a support ticket",
];

export function AssistantWidget() {
  const location = useLocation();
  const navigate = useNavigate();
  const { open, left } = useAssistantPanel();
  const setOpen = (value: boolean) => updateAssistantPanel({ open: value });

  useEffect(() => {
    updateAssistantPanel({ available: true, open: false });
    return () => updateAssistantPanel({ available: false, open: false, left: 0 });
  }, []);

  useEffect(() => {
    const updatePosition = () => {
      const triggers = Array.from(
        document.querySelectorAll<HTMLElement>("[data-assistant-sidebar-trigger]"),
      );
      const sidebar = triggers
        .map((trigger) => trigger.closest("aside"))
        .find((aside) => aside && aside.getClientRects().length > 0);
      updateAssistantPanel({ left: sidebar ? Math.round(sidebar.getBoundingClientRect().right) : 0 });
    };
    updatePosition();
    const observer = new ResizeObserver(updatePosition);
    document
      .querySelectorAll<HTMLElement>("[data-assistant-sidebar-trigger]")
      .forEach((trigger) => {
        const sidebar = trigger.closest("aside");
        if (sidebar) observer.observe(sidebar);
      });
    window.addEventListener("resize", updatePosition);
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === "Escape" && open) updateAssistantPanel({ open: false });
    };
    window.addEventListener("keydown", onKeyDown);
    return () => {
      observer.disconnect();
      window.removeEventListener("resize", updatePosition);
      window.removeEventListener("keydown", onKeyDown);
    };
  }, [open, location.pathname]);
  const [message, setMessage] = useState("");
  const [loading, setLoading] = useState(false);
  const [ticketStep, setTicketStep] = useState<TicketStep>(null);
  const [ticketDraft, setTicketDraft] = useState<TicketDraft>({
    module: "",
    what_tried: "",
    details: "",
  });
  const [conversationId, setConversationId] = useState<string | null>(() => {
    try {
      return localStorage.getItem(STORAGE_KEY);
    } catch {
      return null;
    }
  });
  const [messages, setMessages] = useState<ChatBubble[]>([
    {
      id: "welcome",
      role: "assistant",
      content: crmFeatures.enabled
        ? 'Hi — I\'m the Appointza Assistant. Ask me how to use any module (Bookings, Rooms, Services, CRM/WhatsApp, Templates, Staff, Payments, Reports, or Settings), open screens, or run quick actions. If that doesn\'t help, tap "Raise ticket".'
        : 'Hi — I\'m the Appointza Assistant. Ask me how to use any module (Bookings, Rooms, Services, Templates, Staff, Payments, Reports, or Settings), open screens, or run quick actions. If that doesn\'t help, tap "Raise ticket".',
    },
  ]);
  const [suggestions, setSuggestions] = useState<string[]>(DEFAULT_SUGGESTIONS);
  const bottomRef = useRef<HTMLDivElement | null>(null);
  const conversationIdRef = useRef<string | null>(conversationId);
  const lastHelpQueryRef = useRef<string>("");
  conversationIdRef.current = conversationId;

  useEffect(() => {
    const container = bottomRef.current?.parentElement;
    if (container) container.scrollTop = container.scrollHeight;
  }, [messages, open, loading, ticketStep]);

  const pushAssistant = useCallback((content: string, actions?: AssistantAction[]) => {
    setMessages((prev) => [
      ...prev,
      {
        id: `a-${Date.now()}-${Math.random().toString(36).slice(2, 7)}`,
        role: "assistant",
        content,
        actions: actions ?? [],
      },
    ]);
  }, []);

  const pushUser = useCallback((content: string) => {
    setMessages((prev) => [
      ...prev,
      {
        id: `u-${Date.now()}-${Math.random().toString(36).slice(2, 7)}`,
        role: "user",
        content,
      },
    ]);
  }, []);

  const startTicketFlow = useCallback(
    (suggestedModule?: string) => {
      if (loading) return;
      setTicketDraft({ module: "", what_tried: "", details: "" });
      setTicketStep("module");
      const normalizedModule = SUPPORT_TICKET_MODULES.find(
        (m) => m.toLowerCase() === (suggestedModule || "").trim().toLowerCase(),
      );
      const moduleSuggestions = normalizedModule
        ? [normalizedModule, ...SUPPORT_TICKET_MODULES.filter((m) => m !== normalizedModule)]
        : [...SUPPORT_TICKET_MODULES];
      setSuggestions(moduleSuggestions);
      pushUser("Raise a support ticket");
      pushAssistant(
        normalizedModule
          ? `Sure — I'll collect a few details for our team.\n\nWhich module is this about? (Suggested: ${normalizedModule})`
          : "Sure — I'll collect a few details for our team.\n\nWhich module is this about?",
      );
    },
    [loading, pushAssistant, pushUser],
  );

  const cancelTicketFlow = useCallback(() => {
    setTicketStep(null);
    setTicketDraft({ module: "", what_tried: "", details: "" });
    setSuggestions(DEFAULT_SUGGESTIONS);
    pushAssistant("Okay — ticket cancelled. How else can I help?");
  }, [pushAssistant]);

  const submitTicket = useCallback(
    async (draft: TicketDraft) => {
      setLoading(true);
      try {
        const created = await supportTicketService.create({
          module: draft.module,
          what_tried: draft.what_tried,
          details: draft.details,
          screen_id: screenIdFromPath(location.pathname),
          current_url: location.pathname,
          conversation_id: conversationIdRef.current,
        });
        setTicketStep(null);
        setTicketDraft({ module: "", what_tried: "", details: "" });
        setSuggestions(DEFAULT_SUGGESTIONS);
        pushAssistant(
          `Ticket #${created.id} is open. Our team can see the module, what you tried, and your notes. A super admin will mark it resolved when done.`,
        );
      } catch (err) {
        pushAssistant(
          getApiErrorMessage(err, "Could not create the support ticket. Please try again."),
        );
        setTicketStep("details");
        setSuggestions(["Submit ticket", "Cancel ticket"]);
      } finally {
        setLoading(false);
      }
    },
    [location.pathname, pushAssistant],
  );

  const handleTicketInput = useCallback(
    async (text: string) => {
      const trimmed = text.trim();
      if (!trimmed || !ticketStep || loading) return;

      if (/^cancel(\s+ticket)?$/i.test(trimmed)) {
        pushUser(trimmed);
        cancelTicketFlow();
        return;
      }

      pushUser(trimmed);

      if (ticketStep === "module") {
        setTicketDraft((d) => ({ ...d, module: trimmed }));
        setTicketStep("what_tried");
        const previous = lastHelpQueryRef.current.trim();
        const defaultTried = [
          "Book a room for a guest",
          "Reschedule an appointment",
          ...(crmFeatures.enabled
            ? ["Connect WhatsApp inbox"]
            : ["Update payment settings"]),
          "Cancel ticket",
        ];
        setSuggestions(
          previous && !defaultTried.includes(previous)
            ? [previous, ...defaultTried]
            : defaultTried,
        );
        pushAssistant("Got it. What were you trying to do?");
        return;
      }

      if (ticketStep === "what_tried") {
        setTicketDraft((d) => ({ ...d, what_tried: trimmed }));
        setTicketStep("details");
        setSuggestions([
          "It failed with an error",
          "Nothing happened after I clicked save",
          "Skip extra details",
          "Cancel ticket",
        ]);
        pushAssistant(
          "What went wrong, or any extra detail that would help us? (You can also say \"Skip extra details\".)",
        );
        return;
      }

      if (ticketStep === "details") {
        if (/^submit(\s+ticket)?$/i.test(trimmed)) {
          await submitTicket(ticketDraft);
          return;
        }
        const details = /^skip(\s+extra\s+details)?$/i.test(trimmed) ? "" : trimmed;
        const draft = { ...ticketDraft, details };
        setTicketDraft(draft);
        await submitTicket(draft);
      }
    },
    [cancelTicketFlow, loading, pushAssistant, pushUser, submitTicket, ticketDraft, ticketStep],
  );

  const applyResponse = useCallback(
    (response: Awaited<ReturnType<typeof assistantService.chat>>, autoNavigate = true) => {
      const normalized = normalizeAssistantResponse(response);
      setConversationId(normalized.conversationId || null);
      if (normalized.conversationId) {
        try {
          localStorage.setItem(STORAGE_KEY, normalized.conversationId);
        } catch {
          /* ignore */
        }
      }

      setMessages((prev) => [
        ...prev,
        {
          id: `a-${Date.now()}`,
          role: "assistant",
          content: normalized.message,
          actions: normalized.actions ?? [],
        },
      ]);

      if (normalized.suggestions?.length) {
        setSuggestions(normalized.suggestions);
      }

      const intent = (normalized.intent || "").toUpperCase();
      if (!autoNavigate || intent === "CONFIRM") return;
      const nav = (normalized.actions ?? []).find(
        (a) => (a.type || "").toUpperCase() === "NAVIGATE",
      );
      if (nav) {
        const route = resolveAssistantRoute(nav.screenId, nav.route);
        if (route) window.setTimeout(() => navigate(route), 250);
      }
    },
    [navigate],
  );

  const confirmAction = useCallback(
    async (confirmToken: string) => {
      const token = confirmToken.trim();
      if (!token || loading) return;

      pushUser("Confirm");
      setLoading(true);
      try {
        const response = await assistantService.confirm({
          conversationId: conversationIdRef.current,
          confirmToken: token,
        });
        applyResponse(response, true);
        const activation = response?.businessActivation;
        if (
          activation?.is_first_catalog_item === true &&
          (activation.first_item_type === "service" ||
            activation.first_item_type === "event" ||
            activation.first_item_type === "room")
        ) {
          trackBusinessActivated({
            org_id: activation.org_id ?? null,
            location_id: activation.location_id ?? null,
            first_item_type: activation.first_item_type,
          });
        }
      } catch (err) {
        pushAssistant(
          getApiErrorMessage(
            err,
            "Could not confirm that action. Please try creating again, then tap Confirm.",
          ),
        );
      } finally {
        setLoading(false);
      }
    },
    [applyResponse, loading, pushAssistant, pushUser],
  );

  const onActionClick = useCallback(
    (action: AssistantAction, event?: React.MouseEvent) => {
      event?.preventDefault();
      event?.stopPropagation();
      if (loading) return;

      if (isConfirmAction(action)) {
        const token = action.confirmToken?.trim();
        if (!token) {
          pushAssistant(
            "This confirmation expired. Please send the create request again, then tap Confirm.",
          );
          return;
        }
        void confirmAction(token);
        return;
      }

      if (isCancelAction(action)) {
        setMessages((prev) =>
          prev.map((m) =>
            m.actions?.length
              ? { ...m, actions: m.actions.filter((a) => !isConfirmAction(a) && !isCancelAction(a)) }
              : m,
          ),
        );
        pushAssistant("Okay — I cancelled that action.");
        return;
      }

      if (isRaiseTicketAction(action)) {
        startTicketFlow(action.actionId);
        return;
      }

      const route = resolveAssistantRoute(action.screenId, action.route);
      if (route) navigate(route);
    },
    [confirmAction, loading, navigate, pushAssistant, startTicketFlow],
  );

  const sendText = useCallback(
    async (text: string) => {
      const trimmed = text.trim();
      if (!trimmed || loading) return;

      if (ticketStep) {
        setMessage("");
        await handleTicketInput(trimmed);
        return;
      }

      if (
        /^(raise(\s+a)?\s+support\s+ticket|raise\s+ticket|create(\s+a)?(\s+support)?\s+ticket)$/i.test(
          trimmed,
        )
      ) {
        setMessage("");
        startTicketFlow();
        return;
      }

      if (
        !/^(didn'?t\s+help|did\s+not\s+help|not\s+helpful|still\s+not\s+working)$/i.test(trimmed)
      ) {
        lastHelpQueryRef.current = trimmed;
      }

      pushUser(trimmed);
      setMessage("");
      setLoading(true);

      try {
        const response = await assistantService.chat({
          conversationId: conversationIdRef.current,
          message: trimmed,
          context: {
            screenId: screenIdFromPath(location.pathname),
            language: "en",
            currentUrl: location.pathname,
          },
        });
        const normalized = normalizeAssistantResponse(response);
        applyResponse(normalized, (normalized.intent || "").toUpperCase() !== "CONFIRM");
      } catch (err) {
        pushAssistant(getApiErrorMessage(err, "Sorry, I could not process your request."), [
          { type: "RAISE_TICKET", label: "Raise support ticket" },
        ]);
      } finally {
        setLoading(false);
      }
    },
    [
      applyResponse,
      handleTicketInput,
      loading,
      location.pathname,
      pushAssistant,
      pushUser,
      startTicketFlow,
      ticketStep,
    ],
  );

  const onSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    void sendText(message);
  };

  const placeholder =
    ticketStep === "module"
      ? "Pick a module or type one…"
      : ticketStep === "what_tried"
        ? "What were you trying to do?"
        : ticketStep === "details"
          ? "Extra details (or Skip extra details)"
          : "Ask anything about Appointza…";

  const ui = (
    <div className="appointza-assistant-root" data-ai-assistant="true">
      {open ? (
        <div
          id="appointza-assistant-panel"
          className={cn(
            "fixed z-[9999] flex flex-col overflow-hidden bg-white shadow-xl",
            left > 0
              ? "bottom-0 top-12 border-r border-[#e6eaf0]"
              : "inset-x-2 top-2 bottom-[calc(4.5rem+var(--safe-area-bottom,0px))] rounded-2xl border border-[#e6eaf0] md:inset-x-auto md:left-2 md:w-[360px] md:bottom-14",
          )}
          style={
            left > 0
              ? { left, width: `min(${ASSISTANT_PANEL_WIDTH}px, calc(100vw - ${left}px))` }
              : undefined
          }
          role="dialog"
          aria-label="Appointza Assistant"
        >
          <div className="flex items-center gap-2 border-b border-[#e6eaf0] bg-[#f7f9fc] px-4 py-3">
            <div className="flex h-8 w-8 items-center justify-center rounded-full bg-[#2a5af5] text-white">
              <Bot className="h-4 w-4" />
            </div>
            <div className="min-w-0 flex-1">
              <p className="truncate text-sm font-semibold text-[#1a1a1a]">
                Appointza Assistant
              </p>
              <p className="truncate text-[11px] text-[#7a8494]">
                {ticketStep
                  ? ticketStep === "module"
                    ? "Ticket · choose module"
                    : ticketStep === "what_tried"
                      ? "Ticket · what you tried"
                      : "Ticket · extra details"
                  : `Screen: ${screenIdFromPath(location.pathname)}`}
              </p>
            </div>
            {!ticketStep ? (
              <Button
                type="button"
                variant="ghost"
                size="sm"
                className="h-8 gap-1 px-2 text-[11px] text-[#2a5af5]"
                onClick={() => startTicketFlow()}
                disabled={loading}
                aria-label="Raise support ticket"
              >
                <LifeBuoy className="h-3.5 w-3.5" />
                Raise ticket
              </Button>
            ) : (
              <Button
                type="button"
                variant="ghost"
                size="sm"
                className="h-8 px-2 text-[11px] text-[#5b6572]"
                onClick={cancelTicketFlow}
                disabled={loading}
              >
                Cancel
              </Button>
            )}
            <Button
              type="button"
              variant="ghost"
              size="icon"
              className="h-8 w-8 text-[#7a8494]"
              onClick={() => setOpen(false)}
              aria-label="Close"
            >
              <X className="h-4 w-4" />
            </Button>
          </div>

          <div className="flex-1 space-y-3 overflow-y-auto px-3 py-3">
            {messages.map((item) => (
              <div
                key={item.id}
                className={cn(
                  "max-w-[90%] rounded-2xl px-3 py-2 text-[13px] leading-relaxed",
                  item.role === "user"
                    ? "ml-auto bg-[#2a5af5] text-white"
                    : "mr-auto bg-[#f2f5f9] text-[#1a1a1a]",
                )}
              >
                <p className="whitespace-pre-wrap">{item.content}</p>
                {item.actions?.length ? (
                  <div className="mt-2 flex flex-wrap gap-1.5">
                    {item.actions.map((action, idx) => {
                      const confirm = isConfirmAction(action);
                      const cancel = isCancelAction(action);
                      const raiseTicket = isRaiseTicketAction(action);
                      return (
                        <button
                          key={`${item.id}-a-${idx}`}
                          type="button"
                          data-action-type={action.type || action.label}
                          data-has-token={confirm ? Boolean(action.confirmToken) : undefined}
                          className={cn(
                            "rounded-md px-2.5 py-1.5 text-[12px] font-medium ring-1 cursor-pointer",
                            confirm
                              ? "bg-[#2a5af5] text-white ring-[#2a5af5] hover:bg-[#1f4ad4]"
                              : cancel
                                ? "bg-white text-[#5b6572] ring-[#d7dee8] hover:bg-[#f4f6f9]"
                                : raiseTicket
                                  ? "bg-[#fff8eb] text-[#b45309] ring-[#f3d3a2] hover:bg-[#fef0d4]"
                                  : "bg-white text-[#2a5af5] ring-[#d7e0f5] hover:bg-[#eef3ff]",
                          )}
                          onClick={(e) => onActionClick(action, e)}
                        >
                          {action.label || "Open"}
                        </button>
                      );
                    })}
                  </div>
                ) : null}
              </div>
            ))}
            {loading ? (
              <div className="mr-auto flex items-center gap-2 rounded-2xl bg-[#f2f5f9] px-3 py-2 text-[13px] text-[#5b6572]">
                <Loader2 className="h-3.5 w-3.5 animate-spin" />
                {ticketStep ? "Saving ticket…" : "Thinking…"}
              </div>
            ) : null}
            <div ref={bottomRef} />
          </div>

          {!loading && suggestions.length > 0 ? (
            <div className="flex gap-1.5 overflow-x-auto border-t border-[#eef1f5] px-3 py-2">
              {suggestions.map((s) => (
                <button
                  key={s}
                  type="button"
                  className="shrink-0 rounded-full bg-[#f4f6f9] px-2.5 py-1 text-[11px] text-[#3d4654] hover:bg-[#e8eef8]"
                  onClick={() => void sendText(s)}
                >
                  {s}
                </button>
              ))}
            </div>
          ) : null}

          <form
            onSubmit={onSubmit}
            className="flex items-center gap-2 border-t border-[#e6eaf0] px-3 py-2.5"
          >
            <input
              value={message}
              onChange={(e) => setMessage(e.target.value)}
              placeholder={placeholder}
              className="h-10 min-w-0 flex-1 rounded-xl border border-[#e6eaf0] bg-[#fafbfc] px-3 text-[13px] outline-none ring-[#2a5af5] focus:ring-2"
              disabled={loading}
            />
            <Button
              type="submit"
              size="icon"
              disabled={loading || !message.trim()}
              className="h-10 w-10 rounded-xl bg-[#2a5af5] hover:bg-[#1f4ad4]"
              aria-label="Send"
            >
              <Send className="h-4 w-4" />
            </Button>
          </form>
        </div>
      ) : null}
    </div>
  );

  if (typeof document === "undefined") return null;
  return createPortal(ui, document.body);
}

export default AssistantWidget;
