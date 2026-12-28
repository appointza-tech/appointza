import { Bot } from "lucide-react";
import { cn } from "@/lib/utils";
import { toggleAssistantPanel, useAssistantPanel } from "./assistantPanel";

export function AssistantNavButton({
  collapsed = false,
  mobile = false,
}: {
  collapsed?: boolean;
  mobile?: boolean;
}) {
  const { available, open } = useAssistantPanel();
  if (!available) return null;

  return (
    <button
      type="button"
      onClick={toggleAssistantPanel}
      aria-label={open ? "Close AI Assistant" : "Open AI Assistant"}
      aria-expanded={open}
      aria-controls={open ? "appointza-assistant-panel" : undefined}
      title="AI Assistant"
      {...(!mobile ? { "data-assistant-sidebar-trigger": "" } : {})}
      className={cn(
        mobile
          ? "sticky right-0 z-10 flex w-[4.5rem] shrink-0 flex-col items-center justify-center gap-0.5 border-l border-stone-200 bg-white px-1 py-1.5 text-slate-500 touch-manipulation"
          : cn(
              "relative flex w-full items-center gap-2.5 rounded-md py-2 text-left text-[13px] font-medium transition-colors",
              collapsed ? "justify-center px-2" : "px-3",
              open
                ? "bg-[#eef2ff] text-[#2a5af5]"
                : "text-[#5b6572] hover:bg-[#f4f6f9] hover:text-[#1a1a1a]",
            ),
        mobile && open && "text-blue-600",
      )}
    >
      {mobile ? (
        <>
          <span className={cn("flex h-8 w-8 items-center justify-center rounded-xl", open && "bg-blue-600 text-white")}>
            <Bot className="h-[1.125rem] w-[1.125rem]" strokeWidth={1.75} aria-hidden />
          </span>
          <span className="text-[10px] font-semibold leading-tight">AI Chat</span>
        </>
      ) : (
        <>
          <Bot className="size-[18px] shrink-0 text-[#2a5af5]" strokeWidth={1.75} aria-hidden />
          {!collapsed && <span className="truncate">AI Assistant</span>}
        </>
      )}
    </button>
  );
}
