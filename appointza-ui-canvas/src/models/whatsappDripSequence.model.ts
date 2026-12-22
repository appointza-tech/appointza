import type { WhatsAppCampaignAudienceConfig, WhatsAppCampaignVariableMap } from "@/models/whatsappCampaign.model";

export type WhatsAppDripSequenceDto = {
  id: number;
  organisation_id: number;
  whatsapp_connection_id: number;
  name: string;
  status: string;
  category: string;
  daily_send_limit: number;
  created_at: string;
  updated_at: string;
  steps: WhatsAppDripSequenceStepDto[];
  active_enrollment_count: number;
  business_phone: string;
};

export type WhatsAppDripSequenceStepDto = {
  id: number;
  step_index: number;
  delay_days: number;
  message_template_id: number;
  variable_mapping_json: string;
  template_name: string;
  template_status: string;
};

export type WhatsAppDripSequenceUpsertReq = {
  whatsapp_connection_id: number;
  name: string;
  status?: string;
  category?: string;
  daily_send_limit?: number;
  steps: Array<{
    step_index: number;
    delay_days: number;
    message_template_id: number;
    variable_mapping?: WhatsAppCampaignVariableMap[];
  }>;
};

export type WhatsAppDripEnrollResult = {
  enrolled_count: number;
  skipped_count: number;
  skip_reasons: Record<string, number>;
};

export type WhatsAppDripEnrollLeadsReq = {
  audience?: WhatsAppCampaignAudienceConfig;
};