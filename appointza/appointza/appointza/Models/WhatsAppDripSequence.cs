namespace appointza.Models
{
    public static class WhatsAppDripSequenceStatuses
    {
        public const string Draft = "draft";
        public const string Active = "active";
        public const string Paused = "paused";
        public const string Archived = "archived";
    }

    public static class WhatsAppDripEnrollmentStatuses
    {
        public const string Active = "active";
        public const string Replied = "replied";
        public const string OptedOut = "opted_out";
        public const string Completed = "completed";
        public const string Failed = "failed";
        public const string Cancelled = "cancelled";
    }

    public class WhatsAppDripSequenceDto
    {
        public long id { get; set; }
        public long organisation_id { get; set; }
        public long whatsapp_connection_id { get; set; }
        public string name { get; set; } = string.Empty;
        public string status { get; set; } = WhatsAppDripSequenceStatuses.Draft;
        public string category { get; set; } = WhatsAppConsentPurposes.Marketing;
        public int daily_send_limit { get; set; } = 40;
        public DateTime created_at { get; set; }
        public DateTime updated_at { get; set; }
        public List<WhatsAppDripSequenceStepDto> steps { get; set; } = new();
        public int active_enrollment_count { get; set; }
        public string business_phone { get; set; } = string.Empty;
    }

    public class WhatsAppDripSequenceStepDto
    {
        public long id { get; set; }
        public int step_index { get; set; }
        public int delay_days { get; set; }
        public long message_template_id { get; set; }
        public string variable_mapping_json { get; set; } = "[]";
        public List<WhatsAppCampaignVariableMap>? variable_mapping { get; set; }
        public string template_name { get; set; } = string.Empty;
        public string template_status { get; set; } = string.Empty;
    }

    public class WhatsAppDripEnrollmentDto
    {
        public long id { get; set; }
        public long sequence_id { get; set; }
        public long organisation_id { get; set; }
        public long? lead_id { get; set; }
        public long? enquiry_id { get; set; }
        public string display_name { get; set; } = string.Empty;
        public string phone_normalized { get; set; } = string.Empty;
        public int current_step { get; set; }
        public DateTime next_send_at { get; set; }
        public string status { get; set; } = WhatsAppDripEnrollmentStatuses.Active;
        public DateTime? last_sent_at { get; set; }
        public string last_error { get; set; } = string.Empty;
        public DateTime created_at { get; set; }
        public DateTime updated_at { get; set; }
    }

    public class WhatsAppDripSequenceSelectReq
    {
        public string search { get; set; } = string.Empty;
        public string status { get; set; } = string.Empty;
        public int limit { get; set; } = 50;
        public int offset { get; set; }
    }

    public class WhatsAppDripSequenceUpsertReq
    {
        public long id { get; set; }
        public long whatsapp_connection_id { get; set; }
        public string name { get; set; } = string.Empty;
        public string status { get; set; } = WhatsAppDripSequenceStatuses.Draft;
        public string category { get; set; } = WhatsAppConsentPurposes.Marketing;
        public int daily_send_limit { get; set; } = 40;
        public List<WhatsAppDripSequenceStepUpsert>? steps { get; set; }
    }

    public class WhatsAppDripSequenceStepUpsert
    {
        public int step_index { get; set; }
        public int delay_days { get; set; }
        public long message_template_id { get; set; }
        public List<WhatsAppCampaignVariableMap>? variable_mapping { get; set; }
    }

    public class WhatsAppDripEnrollLeadsReq
    {
        public WhatsAppCampaignAudienceConfig? audience { get; set; }
        public List<WhatsAppDripEnrollLeadItem>? leads { get; set; }
    }

    public class WhatsAppDripEnrollLeadItem
    {
        public long? lead_id { get; set; }
        public long? enquiry_id { get; set; }
        public string display_name { get; set; } = string.Empty;
        public string phone { get; set; } = string.Empty;
    }

    public class WhatsAppDripEnrollResult
    {
        public int enrolled_count { get; set; }
        public int skipped_count { get; set; }
        public Dictionary<string, int> skip_reasons { get; set; } = new();
    }

    public class WhatsAppDripCancelEnrollmentReq
    {
        public long enrollment_id { get; set; }
    }
}