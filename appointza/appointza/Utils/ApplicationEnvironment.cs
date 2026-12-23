using appointza.AI.Providers;

namespace appointza.Utils
{
    public class ApplicationEnvironment
    {
        public string postgresqlconnection { get; set; }
        /// <summary>Campusza product database (school management domain).</summary>
        public string campusza_postgresqlconnection { get; set; }
        public ApplicationEnvironmentAwsS3ConfigData awss3config { get; set; } = new ApplicationEnvironmentAwsS3ConfigData();
        /// <summary>S3-compatible object storage (AWS S3 or Cloudflare R2). Empty keys fall back to local/DB files.</summary>
        public ApplicationEnvironmentMediaStorage media_storage { get; set; } = new ApplicationEnvironmentMediaStorage();
        public string jwtsecret { get; set; }
        public ApplicationEnvironmentRazorpayConfigData razorpay { get; set; } = new ApplicationEnvironmentRazorpayConfigData();
        public ApplicationEnvironmentFirebaseConfigData firebase { get; set; } = new ApplicationEnvironmentFirebaseConfigData();
        public ApplicationEnvironmentWhatsAppConfigData whatsapp { get; set; } = new ApplicationEnvironmentWhatsAppConfigData();
        public ApplicationEnvironmentRedisConfigData redis { get; set; } = new ApplicationEnvironmentRedisConfigData();
        /// <summary>Public app/API origin; from appointza-urls.json when present.</summary>
        public string baseUrl { get; set; }
        /// <summary>Optional template host path; derived from appointza-urls / baseUrl.</summary>
        public string templateBaseUrl { get; set; }
        /// <summary>Optional OpenAI-backed assistant settings (ApplicationSettings:AI).</summary>
        public ApplicationEnvironmentAI AI { get; set; } = new ApplicationEnvironmentAI();
        /// <summary>Optional platform SMTP fallback for transactional booking emails.</summary>
        public ApplicationEnvironmentPlatformEmailConfigData PlatformEmail { get; set; } = new ApplicationEnvironmentPlatformEmailConfigData();
        /// <summary>Salespilot social publishing (OAuth apps, token vault, workers).</summary>
        public ApplicationEnvironmentSalespilot salespilot { get; set; } = new ApplicationEnvironmentSalespilot();
    }

    public class ApplicationEnvironmentSalespilot
    {
        /// <summary>Master key that wraps per-record AES-GCM data keys. Prefer SALESPILOT_TOKEN_MASTER_KEY.</summary>
        public string token_master_key { get; set; } = "";
        public string meta_app_id { get; set; } = "";
        public string meta_app_secret { get; set; } = "";
        public string linkedin_client_id { get; set; } = "";
        public string linkedin_client_secret { get; set; } = "";
        public string linkedin_version { get; set; } = "202411";
        public string oauth_redirect_uri { get; set; } = "";
        /// <summary>When true, adapters never call live networks.</summary>
        public bool sandbox_mode { get; set; } = false;
        public int publish_poll_interval_ms { get; set; } = 5000;
        public int publish_batch_size { get; set; } = 8;
        public int max_publish_attempts { get; set; } = 6;
        public int refresh_poll_interval_ms { get; set; } = 60000;
        public int refresh_lookahead_hours { get; set; } = 24;
    }

    public class ApplicationEnvironmentPlatformEmailConfigData
    {
        public string SmtpHost { get; set; } = "";
        public int Port { get; set; } = 587;
        public string Username { get; set; } = "";
        public string Password { get; set; } = "";
        public string FromEmail { get; set; } = "";
        public string FromName { get; set; } = "Appointza";
        public bool EnableSsl { get; set; } = true;
    }
    public class ApplicationEnvironmentMediaStorage
    {
        /// <summary>auto | s3 | r2 | local. auto enables object storage when bucket + keys are set.</summary>
        public string provider { get; set; } = "auto";
        public string bucket { get; set; } = "";
        public string access_key { get; set; } = "";
        public string secret_key { get; set; } = "";
        /// <summary>R2/S3-compatible endpoint, e.g. https://&lt;accountid&gt;.r2.cloudflarestorage.com</summary>
        public string endpoint { get; set; } = "";
        public string region { get; set; } = "auto";
        /// <summary>Public CDN origin for uploaded objects, e.g. https://media.appointza.com</summary>
        public string public_base_url { get; set; } = "";
        public string path_prefix { get; set; } = "appointza";
    }

    public class ApplicationEnvironmentAwsS3ConfigData
    {
        public bool iss3enabled { get; set; }
        public string endpoint { get; set; }
        public string accesskey { get; set; }
        public string secretaccesskey { get; set; }
        public string bucketname { get; set; }
        public string path { get; set; }
    }

    public class ApplicationEnvironmentRazorpayConfigData
    {
        public string key_id { get; set; }
        public string key_secret { get; set; }
        public bool is_test_mode { get; set; }
    }

    public class ApplicationEnvironmentFirebaseConfigData
    {
        public string server_key { get; set; }
        public string sender_id { get; set; }
        public string project_id { get; set; }
    }

    public class ApplicationEnvironmentWhatsAppConfigData
    {
        public string api_key { get; set; }
        public string phone_number_id { get; set; }
        public string api_version { get; set; }
        public string base_url { get; set; }
        /// <summary>Meta app secret for X-Hub-Signature-256 verification (server only).</summary>
        public string app_secret { get; set; }
        /// <summary>Webhook verify token for Meta GET challenge (server only).</summary>
        public string verify_token { get; set; }
        /// <summary>
        /// Public HTTPS callback Meta should POST real inbound messages to
        /// (also used as the phone-number webhook override). Example:
        /// https://appointza.com/api/webhooks/whatsapp
        /// </summary>
        public string webhook_callback_url { get; set; }
        /// <summary>
        /// Config kill-switch. When false, no outbound Meta sends (inbox/campaign/automation).
        /// DB table whatsapp_outbound_control can also pause outbound at runtime.
        /// </summary>
        public bool outbound_enabled { get; set; } = true;
        public WhatsAppWebhookWorkerOptions webhook_worker { get; set; } = new WhatsAppWebhookWorkerOptions();
        public WhatsAppCampaignWorkerOptions campaign_worker { get; set; } = new WhatsAppCampaignWorkerOptions();
        public WhatsAppAutomationWorkerOptions automation_worker { get; set; } = new WhatsAppAutomationWorkerOptions();
    }

    public class WhatsAppAutomationWorkerOptions
    {
        public int poll_interval_ms { get; set; } = 5000;
        public int batch_size { get; set; } = 15;
        public int max_attempts { get; set; } = 5;
        public int lease_seconds { get; set; } = 90;
        public int send_delay_ms { get; set; } = 200;
    }

    public class WhatsAppWebhookWorkerOptions
    {
        public int poll_interval_ms { get; set; } = 3000;
        public int batch_size { get; set; } = 10;
        public int max_retries { get; set; } = 5;
    }

    public class WhatsAppCampaignWorkerOptions
    {
        public int poll_interval_ms { get; set; } = 4000;
        public int campaign_batch_size { get; set; } = 3;
        public int recipient_batch_size { get; set; } = 10;
        public int max_attempts { get; set; } = 5;
        public int lease_seconds { get; set; } = 90;
        public int send_delay_ms { get; set; } = 250;
        public int max_sends_per_minute { get; set; } = 60;
    }

    public class ApplicationEnvironmentRedisConfigData
    {
        public string connection_string { get; set; }
        public string instance_name { get; set; }
        public int default_database { get; set; }
    }
}
