import type { WhatsAppTemplateCreateReq } from "@/models/whatsappTemplate.model";
import { TEMPLATE_VARIABLE_OPTIONS } from "@/models/whatsappTemplate.model";

export type WhatsAppTemplatePreset = {
  id: string;
  label: string;
  description: string;
  draft: Omit<WhatsAppTemplateCreateReq, "variable_mappings"> & {
    body_examples: string[];
  };
};

/** Meta-style UTILITY presets — submitted to Graph API via create + submit. */
export const WHATSAPP_TEMPLATE_META_PRESETS: WhatsAppTemplatePreset[] = [
  {
    id: "booking_confirmation",
    label: "Booking confirmation",
    description: "Sent after a new booking is created.",
    draft: {
      template_name: "booking_confirmation",
      language_code: "en_US",
      category: "UTILITY",
      header_type: "NONE",
      header_text: "",
      header_example: "",
      body_text:
        "Hi {{1}}, your booking with {{2}} is confirmed for {{3}}. Reply here if you need to reschedule.",
      footer_text: "",
      body_examples: ["Ada", "Acme Spa", "Mon 10:00 AM"],
      submit: true,
    },
  },
  {
    id: "appointment_reminder",
    label: "Appointment reminder",
    description: "Reminder before the scheduled visit.",
    draft: {
      template_name: "appointment_reminder",
      language_code: "en_US",
      category: "UTILITY",
      header_type: "NONE",
      header_text: "",
      header_example: "",
      body_text: "Reminder: Hi {{1}}, your appointment is on {{2}}. See you soon!",
      footer_text: "",
      body_examples: ["Ada", "Tomorrow 10:00 AM"],
      submit: true,
    },
  },
  {
    id: "payment_received",
    label: "Payment received",
    description: "Acknowledgement after payment is captured.",
    draft: {
      template_name: "payment_received",
      language_code: "en_US",
      category: "UTILITY",
      header_type: "NONE",
      header_text: "",
      header_example: "",
      body_text: "Hi {{1}}, we received your payment of {{2}}. Thank you!",
      footer_text: "",
      body_examples: ["Ada", "₹500"],
      submit: true,
    },
  },
];

export function templatePresetCreateBody(
  preset: WhatsAppTemplatePreset,
): WhatsAppTemplateCreateReq {
  const indexes = [...preset.draft.body_text.matchAll(/\{\{(\d+)\}\}/g)].map((m) => Number(m[1]));
  const unique = [...new Set(indexes)].sort((a, b) => a - b);
  const mappings = unique.map((index) => {
    const opt =
      TEMPLATE_VARIABLE_OPTIONS[Math.min(index - 1, TEMPLATE_VARIABLE_OPTIONS.length - 1)];
    return {
      index,
      placeholder: `{{${index}}}`,
      mapping_key: opt?.key || "customer_name",
      label: opt?.label || `Variable ${index}`,
    };
  });
  return {
    ...preset.draft,
    variable_mappings: mappings,
    submit: preset.draft.submit ?? true,
  };
}