interface AssistantClientContext {
  screenId: string;
  language: string;
  currentUrl?: string;
}

export interface AssistantChatRequest {
  conversationId?: string | null;
  message: string;
  context: AssistantClientContext;
}

export interface AssistantAction {
  type: string;
  screenId?: string;
  route?: string;
  label: string;
  confirmToken?: string;
  actionId?: string;
}

export interface AssistantConfirmRequest {
  conversationId?: string | null;
  confirmToken: string;
}

export interface AssistantChatResponse {
  conversationId: string;
  message: string;
  intent: string;
  actions: AssistantAction[];
  suggestions: string[];
  /** Present when a confirmed create was the organisation's first service, event, or room. */
  businessActivation?: {
    is_first_catalog_item?: boolean;
    first_item_type?: string;
    org_id?: number;
    location_id?: number;
  } | null;
}

export interface AssistantStatusResponse {
  enabled: boolean;
  aiConfigured: boolean;
  assistantName: string;
  provider: string;
}

export interface ChatBubble {
  id: string;
  role: "user" | "assistant";
  content: string;
  actions?: AssistantAction[];
}
