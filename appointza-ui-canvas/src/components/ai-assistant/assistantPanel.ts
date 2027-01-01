import { useSyncExternalStore } from "react";

export const ASSISTANT_PANEL_WIDTH = 360;

type AssistantPanelState = {
  available: boolean;
  open: boolean;
  left: number;
};

let state: AssistantPanelState = { available: false, open: false, left: 0 };
const listeners = new Set<() => void>();

export function updateAssistantPanel(patch: Partial<AssistantPanelState>) {
  const next = { ...state, ...patch };
  if (
    next.available === state.available &&
    next.open === state.open &&
    next.left === state.left
  ) return;
  state = next;
  listeners.forEach((listener) => listener());
}

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

export function useAssistantPanel() {
  return useSyncExternalStore(subscribe, () => state, () => state);
}

export function toggleAssistantPanel() {
  if (state.available) updateAssistantPanel({ open: !state.open });
}
