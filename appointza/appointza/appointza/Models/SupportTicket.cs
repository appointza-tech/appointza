namespace appointza.Models
{
    public class SupportTicket
    {
        public long id { get; set; }
        public long organisation_id { get; set; }
        public long user_id { get; set; }
        public Guid? conversation_id { get; set; }
        public string module { get; set; } = "";
        public string what_tried { get; set; } = "";
        public string details { get; set; } = "";
        public string screen_id { get; set; } = "";
        public string current_url { get; set; } = "";
        public string status { get; set; } = "open";
        public DateTime? resolved_at { get; set; }
        public long? resolved_by { get; set; }
        public string resolver_notes { get; set; } = "";
        public DateTime created_at { get; set; }
        public DateTime updated_at { get; set; }

        /// <summary>Joined display fields for super admin list.</summary>
        public string organisation_name { get; set; } = "";
        public string user_name { get; set; } = "";
        public string user_email { get; set; } = "";
        public string user_mobile { get; set; } = "";
    }

    public class SupportTicketCreateReq
    {
        public string module { get; set; } = "";
        public string what_tried { get; set; } = "";
        public string details { get; set; } = "";
        public string? screen_id { get; set; }
        public string? current_url { get; set; }
        public string? conversation_id { get; set; }
    }

    public class SupportTicketSelectReq
    {
        public long id { get; set; }
        public string? status { get; set; }
        public string? search { get; set; }
        public long organisation_id { get; set; }
        public long user_id { get; set; }
        public int page { get; set; } = 1;
        public int page_size { get; set; } = 20;
    }

    public class SupportTicketListRes
    {
        public List<SupportTicket> items { get; set; } = new();
        public long total { get; set; }
        public int page { get; set; }
        public int page_size { get; set; }
    }

    public class SupportTicketResolveReq
    {
        public long id { get; set; }
        public string? resolver_notes { get; set; }
    }
}
