namespace appointza.Models
{
    public class Enquiry
    {
        public long id { get; set; }
        public string name { get; set; }
        public string email { get; set; }
        public string mobile { get; set; }
        public string message { get; set; }
        public long organisation_id { get; set; }
        public long created_by { get; set; }
        public string notes { get; set; }
        public string status { get; set; } = "new";
        public string source { get; set; }
        public bool is_active { get; set; } = true;
        public string ip_address { get; set; }
        public DateTime created_at { get; set; }
        public DateTime updated_at { get; set; }

        // CRM lead fields
        public string business_name { get; set; }
        public string owner_name { get; set; }
        public string category { get; set; }
        public string website { get; set; }
        public string google_maps_link { get; set; }
        public string address { get; set; }
        public string pin_code { get; set; }
        public string area { get; set; }
        public string city { get; set; }
        public string state { get; set; }
        public string lead_type { get; set; }
        public string tags { get; set; }

        /// <summary>Booked customer (users.id) when <c>enquiries.user_id</c> column exists.</summary>
        public long user_id { get; set; }

        /// <summary>Populated on org lead list reads — appointment count for linked customer.</summary>
        public int? customer_appointment_count { get; set; }

        /// <summary>Populated on org lead list reads — last appointment date for linked customer.</summary>
        public DateTime? customer_last_booking_at { get; set; }
    }

    public class EnquirySelectReq
    {
        public long id { get; set; }
        public long organisation_id { get; set; }
        public string status { get; set; }
        public string source { get; set; }
        public bool? is_active { get; set; }
        public int? page { get; set; }
        public int? pageSize { get; set; }
    }

    public class EnquiryDeleteReq
    {
        public long id { get; set; }
    }

    public class EnquiryBulkImportReq
    {
        public long organisation_id { get; set; }
        /// <summary>skip | update — when mobile already exists for the organisation.</summary>
        public string duplicate_mode { get; set; } = "skip";
        public List<Enquiry> items { get; set; } = new();
    }

    public class EnquiryBulkImportRowResult
    {
        public int row { get; set; }
        public bool success { get; set; }
        public long id { get; set; }
        public string name { get; set; } = "";
        public string error { get; set; } = "";
        public string action { get; set; } = ""; // imported | updated | skipped | failed
    }

    public class EnquiryBulkImportRes
    {
        public int total { get; set; }
        public int imported { get; set; }
        public int updated { get; set; }
        public int skipped { get; set; }
        public int failed { get; set; }
        public List<EnquiryBulkImportRowResult> results { get; set; } = new();
    }
}
