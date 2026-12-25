using appointza.Models;

namespace appointza.Services
{
    public class SocialPublishRequest
    {
        public string Network { get; set; } = "";
        public string AccessToken { get; set; } = "";
        public string ExternalAccountId { get; set; } = "";
        public string Caption { get; set; } = "";
        public string? BodyOverride { get; set; }
        public string NetworkOptionsJson { get; set; } = "{}";
        public List<SocialMediaAssetDto> Media { get; set; } = new();
        public string IdempotencyKey { get; set; } = "";
        public string? ExistingExternalPostId { get; set; }
        public string? ContainerId { get; set; }
        public bool DryRun { get; set; }
    }

    public class SocialOAuthExchangeResult
    {
        public string ExternalId { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public string Handle { get; set; } = "";
        public string AvatarUrl { get; set; } = "";
        public SocialTokenSet Tokens { get; set; } = new();
    }

    public interface ISocialNetworkAdapter
    {
        string Network { get; }
        bool SupportsLiveOAuth { get; }
        string BuildAuthorizeUrl(string state, string redirectUri);
        Task<SocialOAuthExchangeResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken ct);
        Task<SocialTokenSet> RefreshAsync(SocialTokenSet current, CancellationToken ct);
        Task<SocialOAuthExchangeResult> ConnectBlueskyAsync(string identifier, string appPassword, CancellationToken ct);
        List<SocialValidationIssue> Validate(string? caption, IReadOnlyList<SocialMediaAssetDto> media);
        Task<SocialPublishResult> PublishAsync(SocialPublishRequest request, CancellationToken ct);
        Task<bool> HealthCheckAsync(string accessToken, string externalId, CancellationToken ct);
    }
}
