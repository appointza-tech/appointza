export const SUPPORT_TICKET_MODULES = [
  "Bookings / Appointments",
  "Rooms / Hospitality",
  "Services / Catalogue",
  "CRM / WhatsApp",
  "Templates / Website",
  "Staff",
  "Payments / Billing",
  "Profile / Settings",
  "Reports",
  "Other",
] as const;

export type SupportTicketModule = (typeof SUPPORT_TICKET_MODULES)[number];

export type SupportTicketStatus = "open" | "resolved";

export type SupportTicketCreateReq = {
  module: string;
  what_tried: string;
  details?: string;
  screen_id?: string;
  current_url?: string;
  conversation_id?: string | null;
};

export type SupportTicket = {
  id: number;
  organisation_id: number;
  user_id: number;
  conversation_id?: string | null;
  module: string;
  what_tried: string;
  details: string;
  screen_id: string;
  current_url: string;
  status: SupportTicketStatus | string;
  resolved_at?: string | null;
  resolved_by?: number | null;
  resolver_notes?: string;
  created_at: string;
  updated_at: string;
  organisation_name?: string;
  user_name?: string;
  user_email?: string;
  user_mobile?: string;
};

export type SupportTicketListRes = {
  items: SupportTicket[];
  total: number;
  page: number;
  page_size: number;
};

export type SupportTicketSelectReq = {
  id?: number;
  status?: string | null;
  search?: string | null;
  organisation_id?: number;
  user_id?: number;
  page?: number;
  page_size?: number;
};
