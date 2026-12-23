namespace appointza.Models
{
    public static class SocialNetworks
    {
        public const string FacebookPage = "facebook_page";
        public const string Instagram = "instagram";
        public const string LinkedIn = "linkedin";
        public const string Threads = "threads";
        public const string Bluesky = "bluesky";
        public const string X = "x";
        public const string TikTok = "tiktok";
        public const string YouTube = "youtube";
        public const string Pinterest = "pinterest";

        public static readonly string[] Phase1 =
        {
            FacebookPage, Instagram, LinkedIn, Threads, Bluesky
        };

        public static readonly string[] All =
        {
            FacebookPage, Instagram, LinkedIn, Threads, Bluesky, X, TikTok, YouTube, Pinterest
        };

        public static bool IsKnown(string? network) =>
            All.Contains((network ?? "").Trim().ToLowerInvariant());

        public static bool IsPhase1(string? network) =>
            Phase1.Contains((network ?? "").Trim().ToLowerInvariant());
    }

    public static class SocialAccountStatuses
    {
        public const string Connected = "connected";
        public const string NeedsReconnect = "needs_reconnect";
        public const string Revoked = "revoked";
        public const string Disabled = "disabled";
    }

    public static class SocialPostStatuses
    {
        public const string Draft = "draft";
        public const string Scheduled = "scheduled";
        public const string Publishing = "publishing";
        public const string Published = "published";
        public const string PartiallyPublished = "partially_published";
        public const string Failed = "failed";
        public const string Cancelled = "cancelled";
    }

    public static class SocialTargetStatuses
    {
        public const string Scheduled = "scheduled";
        public const string Queued = "queued";
        public const string Publishing = "publishing";
        public const string Published = "published";
        public const string Retrying = "retrying";
        public const string Failed = "failed";
        public const string Skipped = "skipped";
    }

    public static class SocialErrorClasses
    {
        public const string Auth = "auth";
        public const string RateLimit = "rate_limit";
        public const string Validation = "validation";
        public const string Transient = "transient";
        public const string Permanent = "permanent";
    }

    public static class SocialMediaKinds
    {
        public const string Image = "image";
        public const string Video = "video";
        public const string Gif = "gif";
        public const string Document = "document";
    }

    public enum SocialActorKind
    {
        Anonymous = 0,
        Customer = 1,
        Staff = 2,
        Owner = 3,
    }

    public enum SocialAction
    {
        View = 1,
        Compose = 2,
        Publish = 3,
        ManageAccounts = 4,
    }

    public class SocialAccountDto
    {
        public Guid id { get; set; }
        public long organisation_id { get; set; }
        public string network { get; set; } = "";
        public string external_id { get; set; } = "";
        public string display_name { get; set; } = "";
        public string handle { get; set; } = "";
        public string avatar_url { get; set; } = "";
        public string status { get; set; } = SocialAccountStatuses.Connected;
        public long? connected_by_user_id { get; set; }
        public DateTime? last_synced_at { get; set; }
        public DateTime created_at { get; set; }
        public DateTime updated_at { get; set; }
        public DateTime? access_expires_at { get; set; }
        public DateTime? refresh_expires_at { get; set; }
        public bool expiry_warning { get; set; }
        public string health { get; set; } = "ok";
        public string[] scopes { get; set; } = Array.Empty<string>();
    }

    public class SocialOAuthStartReq
    {
        public string network { get; set; } = "";
        public string? redirect_uri { get; set; }
    }

    public class SocialOAuthStartRes
    {
        public string network { get; set; } = "";
        public string authorize_url { get; set; } = "";
        public string state { get; set; } = "";
        public bool sandbox { get; set; }
        public string message { get; set; } = "";
    }

    public class SocialBlueskyConnectReq
    {
        public string identifier { get; set; } = "";
        public string app_password { get; set; } = "";
    }

    public class SocialSandboxConnectReq
    {
        public string network { get; set; } = "";
        public string? display_name { get; set; }
        public string? handle { get; set; }
    }

    public class SocialAccountToggleReq
    {
        public bool enabled { get; set; } = true;
    }

    public class SocialMediaAssetDto
    {
        public Guid id { get; set; }
        public long organisation_id { get; set; }
        public string kind { get; set; } = SocialMediaKinds.Image;
        public string storage_key { get; set; } = "";
        public string public_url { get; set; } = "";
        public string mime_type { get; set; } = "";
        public long bytes { get; set; }
        public int? width { get; set; }
        public int? height { get; set; }
        public int? duration_ms { get; set; }
        public string alt_text { get; set; } = "";
        public string variants_json { get; set; } = "[]";
        public DateTime created_at { get; set; }
    }

    public class SocialPostTargetDto
    {
        public Guid id { get; set; }
        public Guid post_id { get; set; }
        public Guid social_account_id { get; set; }
        public string network { get; set; } = "";
        public string account_name { get; set; } = "";
        public string? body_override { get; set; }
        public string network_options_json { get; set; } = "{}";
        public string status { get; set; } = SocialTargetStatuses.Scheduled;
        public string idempotency_key { get; set; } = "";
        public int attempt_count { get; set; }
        public DateTime? next_attempt_at { get; set; }
        public string? external_post_id { get; set; }
        public string? permalink { get; set; }
        public string? last_error_code { get; set; }
        public string? last_error_message { get; set; }
        public DateTime? published_at { get; set; }
    }

    public class SocialPostDto
    {
        public Guid id { get; set; }
        public long organisation_id { get; set; }
        public long author_user_id { get; set; }
        public string body { get; set; } = "";
        public string status { get; set; } = SocialPostStatuses.Draft;
        public DateTime? scheduled_at { get; set; }
        public string scheduled_tz { get; set; } = "Asia/Kolkata";
        public string[] campaign_tags { get; set; } = Array.Empty<string>();
        public DateTime created_at { get; set; }
        public DateTime updated_at { get; set; }
        public List<SocialPostTargetDto> targets { get; set; } = new();
        public List<SocialMediaAssetDto> media { get; set; } = new();
    }

    public class SocialPostTargetUpsert
    {
        public Guid social_account_id { get; set; }
        public string? body_override { get; set; }
        public string? network_options_json { get; set; }
    }

    public class SocialPostUpsertReq
    {
        public string body { get; set; } = "";
        public string status { get; set; } = SocialPostStatuses.Draft;
        public DateTime? scheduled_at { get; set; }
        public string scheduled_tz { get; set; } = "Asia/Kolkata";
        public string[]? campaign_tags { get; set; }
        public List<SocialPostTargetUpsert> targets { get; set; } = new();
        public List<Guid> media_asset_ids { get; set; } = new();
        public bool publish_now { get; set; }
    }

    public class SocialCalendarQuery
    {
        public DateTime from_utc { get; set; }
        public DateTime to_utc { get; set; }
        public string? status { get; set; }
        public string? network { get; set; }
    }

    public class SocialRescheduleReq
    {
        public DateTime scheduled_at { get; set; }
        public string? scheduled_tz { get; set; }
    }

    public class SocialPublishAttemptDto
    {
        public long id { get; set; }
        public Guid post_target_id { get; set; }
        public int attempt_no { get; set; }
        public DateTime started_at { get; set; }
        public DateTime? finished_at { get; set; }
        public int? http_status { get; set; }
        public string? error_class { get; set; }
        public string? response_excerpt { get; set; }
    }

    public class SocialBookingLinksDto
    {
        public string booking_url { get; set; } = "";
        public string slug { get; set; } = "";
        public List<SocialPromoLinkDto> promo_links { get; set; } = new();
    }

    public class SocialPromoLinkDto
    {
        public string kind { get; set; } = "";
        public string label { get; set; } = "";
        public string url { get; set; } = "";
    }

    public class SocialCaptionLimitDto
    {
        public string network { get; set; } = "";
        public int max_graphemes { get; set; }
        public bool counts_urls_as_fixed { get; set; }
        public int url_weight { get; set; }
        public bool media_required { get; set; }
        public int max_images { get; set; }
        public int max_videos { get; set; }
        public string notes { get; set; } = "";
    }

    public class SocialValidationIssue
    {
        public string network { get; set; } = "";
        public string code { get; set; } = "";
        public string message { get; set; } = "";
    }

    public class SocialPublishResult
    {
        public bool success { get; set; }
        public string? external_post_id { get; set; }
        public string? permalink { get; set; }
        public string? container_id { get; set; }
        public int? http_status { get; set; }
        public string error_class { get; set; } = SocialErrorClasses.Permanent;
        public string error_code { get; set; } = "";
        public string error_message { get; set; } = "";
        public string response_excerpt { get; set; } = "";
        public bool sandbox { get; set; }
    }

    public class SocialTokenSet
    {
        public string AccessToken { get; set; } = "";
        public string? RefreshToken { get; set; }
        public DateTime? AccessExpiresAt { get; set; }
        public DateTime? RefreshExpiresAt { get; set; }
        public string[] Scopes { get; set; } = Array.Empty<string>();
    }

    public class SocialEncryptedTokenRecord
    {
        public byte[] AccessTokenEnc { get; set; } = Array.Empty<byte>();
        public byte[]? RefreshTokenEnc { get; set; }
        public byte[] DekWrapped { get; set; } = Array.Empty<byte>();
    }
}
