using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using appointza.Models;
using appointza.Utils;
using Microsoft.Extensions.Options;

namespace appointza.Services
{
    public abstract class SocialNetworkAdapterBase : ISocialNetworkAdapter
    {
        protected readonly HttpClient Http;
        protected readonly ApplicationEnvironmentSalespilot Config;
        protected readonly ILogger Logger;

        protected SocialNetworkAdapterBase(
            HttpClient http,
            IOptions<ApplicationEnvironment> settings,
            ILogger logger)
        {
            Http = http;
            Config = settings.Value.salespilot ?? new ApplicationEnvironmentSalespilot();
            Logger = logger;
        }

        public abstract string Network { get; }
        public abstract bool SupportsLiveOAuth { get; }

        public virtual string BuildAuthorizeUrl(string state, string redirectUri) => "";

        public virtual Task<SocialOAuthExchangeResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken ct) =>
            Task.FromResult(SandboxProfile(Network, "oauth"));

        public virtual Task<SocialTokenSet> RefreshAsync(SocialTokenSet current, CancellationToken ct) =>
            Task.FromResult(current);

        public virtual Task<SocialOAuthExchangeResult> ConnectBlueskyAsync(string identifier, string appPassword, CancellationToken ct) =>
            throw new InvalidOperationException("Bluesky connect is only supported on the Bluesky adapter.");

        public List<SocialValidationIssue> Validate(string? caption, IReadOnlyList<SocialMediaAssetDto> media) =>
            SocialCaptionRules.Validate(Network, caption, media);

        public async Task<SocialPublishResult> PublishAsync(SocialPublishRequest request, CancellationToken ct)
        {
            if (SocialPublishStateMachine.ShouldSkipNetworkCall(request.ExistingExternalPostId, null))
            {
                return new SocialPublishResult
                {
                    success = true,
                    external_post_id = request.ExistingExternalPostId,
                    sandbox = request.DryRun || !SupportsLiveOAuth,
                };
            }

            var caption = string.IsNullOrWhiteSpace(request.BodyOverride) ? request.Caption : request.BodyOverride!;
            var issues = Validate(caption, request.Media);
            if (issues.Count > 0)
            {
                return new SocialPublishResult
                {
                    success = false,
                    error_class = SocialErrorClasses.Validation,
                    error_code = issues[0].code,
                    error_message = issues[0].message,
                };
            }

            if (request.DryRun || !SupportsLiveOAuth || string.IsNullOrWhiteSpace(request.AccessToken) || request.AccessToken.StartsWith("sandbox:", StringComparison.Ordinal))
            {
                var fakeId = "sandbox_" + Guid.NewGuid().ToString("N")[..12];
                return new SocialPublishResult
                {
                    success = true,
                    external_post_id = fakeId,
                    permalink = $"https://sandbox.appointza.local/{Network}/{fakeId}",
                    sandbox = true,
                    http_status = 200,
                    response_excerpt = "sandbox publish",
                };
            }

            try
            {
                return await PublishLiveAsync(request, caption, ct);
            }
            catch (TaskCanceledException)
            {
                return Transient("timeout", "The social network timed out.");
            }
            catch (HttpRequestException ex)
            {
                return Transient("http", ex.Message);
            }
        }

        public virtual async Task<bool> HealthCheckAsync(string accessToken, string externalId, CancellationToken ct)
        {
            if (!SupportsLiveOAuth || accessToken.StartsWith("sandbox:", StringComparison.Ordinal))
                return true;
            try
            {
                var result = await PublishHealthLiveAsync(accessToken, externalId, ct);
                return result;
            }
            catch
            {
                return false;
            }
        }

        protected abstract Task<SocialPublishResult> PublishLiveAsync(SocialPublishRequest request, string caption, CancellationToken ct);
        protected virtual Task<bool> PublishHealthLiveAsync(string accessToken, string externalId, CancellationToken ct) =>
            Task.FromResult(true);

        protected static SocialOAuthExchangeResult SandboxProfile(string network, string suffix) => new()
        {
            ExternalId = $"sandbox-{network}-{suffix}",
            DisplayName = $"Sandbox {network}",
            Handle = $"@sandbox_{network}",
            Tokens = new SocialTokenSet
            {
                AccessToken = $"sandbox:{network}:{Guid.NewGuid():N}",
                RefreshToken = $"sandbox-refresh:{network}",
                AccessExpiresAt = DateTime.UtcNow.AddDays(60),
                Scopes = new[] { "sandbox" },
            }
        };

        protected static SocialPublishResult ClassifyHttp(int status, string body)
        {
            var excerpt = Truncate(body, 400);
            if (status is 401 or 403)
                return Fail(SocialErrorClasses.Auth, "auth", "The social account needs to be reconnected.", status, excerpt);
            if (status == 429)
                return Fail(SocialErrorClasses.RateLimit, "rate_limit", "Rate limited by the social network.", status, excerpt);
            if (status >= 500)
                return Fail(SocialErrorClasses.Transient, "upstream", "The social network returned a server error.", status, excerpt);
            if (status >= 400)
                return Fail(SocialErrorClasses.Validation, "validation", "The social network rejected the post.", status, excerpt);
            return Fail(SocialErrorClasses.Permanent, "unknown", "Unexpected social network response.", status, excerpt);
        }

        protected static SocialPublishResult Fail(string cls, string code, string message, int? status, string excerpt) => new()
        {
            success = false,
            error_class = cls,
            error_code = code,
            error_message = message,
            http_status = status,
            response_excerpt = excerpt,
        };

        protected static SocialPublishResult Transient(string code, string message) =>
            Fail(SocialErrorClasses.Transient, code, message, null, message);

        protected static string Truncate(string? value, int max) =>
            string.IsNullOrEmpty(value) ? "" : value.Length <= max ? value : value[..max];

        protected async Task<(int status, string body)> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            using var resp = await Http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            return ((int)resp.StatusCode, body);
        }

        protected static string? JsonString(string json, params string[] path)
        {
            try
            {
                using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
                JsonElement el = doc.RootElement;
                foreach (var p in path)
                {
                    if (el.ValueKind != JsonValueKind.Object || !el.TryGetProperty(p, out el))
                        return null;
                }
                return el.ValueKind == JsonValueKind.String ? el.GetString() : el.ToString();
            }
            catch
            {
                return null;
            }
        }
    }

    public class FacebookPageAdapter : SocialNetworkAdapterBase
    {
        public FacebookPageAdapter(HttpClient http, IOptions<ApplicationEnvironment> settings, ILogger<FacebookPageAdapter> logger)
            : base(http, settings, logger) { }

        public override string Network => SocialNetworks.FacebookPage;
        public override bool SupportsLiveOAuth =>
            !string.IsNullOrWhiteSpace(Config.meta_app_id) && !string.IsNullOrWhiteSpace(Config.meta_app_secret);

        public override string BuildAuthorizeUrl(string state, string redirectUri)
        {
            var scopes = "pages_show_list,pages_manage_posts,pages_read_engagement,business_management";
            return "https://www.facebook.com/v22.0/dialog/oauth" +
                   $"?client_id={Uri.EscapeDataString(Config.meta_app_id)}" +
                   $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
                   $"&state={Uri.EscapeDataString(state)}" +
                   $"&scope={Uri.EscapeDataString(scopes)}" +
                   "&response_type=code";
        }

        public override async Task<SocialOAuthExchangeResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken ct)
        {
            var tokenUrl = "https://graph.facebook.com/v22.0/oauth/access_token" +
                           $"?client_id={Uri.EscapeDataString(Config.meta_app_id)}" +
                           $"&client_secret={Uri.EscapeDataString(Config.meta_app_secret)}" +
                           $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
                           $"&code={Uri.EscapeDataString(code)}";
            var (status, body) = await SendAsync(new HttpRequestMessage(HttpMethod.Get, tokenUrl), ct);
            if (status >= 400) throw new Exception("Facebook token exchange failed.");
            var userToken = JsonString(body, "access_token") ?? "";
            var pagesUrl = $"https://graph.facebook.com/v22.0/me/accounts?access_token={Uri.EscapeDataString(userToken)}";
            var (pStatus, pBody) = await SendAsync(new HttpRequestMessage(HttpMethod.Get, pagesUrl), ct);
            if (pStatus >= 400) throw new Exception("Facebook Page lookup failed.");
            using var doc = JsonDocument.Parse(pBody);
            var first = doc.RootElement.GetProperty("data").EnumerateArray().FirstOrDefault();
            if (first.ValueKind != JsonValueKind.Object)
                throw new Exception("No Facebook Page was returned for this login.");
            var pageToken = first.GetProperty("access_token").GetString() ?? userToken;
            return new SocialOAuthExchangeResult
            {
                ExternalId = first.GetProperty("id").GetString() ?? "",
                DisplayName = first.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
                Handle = first.TryGetProperty("name", out var h) ? h.GetString() ?? "" : "",
                Tokens = new SocialTokenSet
                {
                    AccessToken = pageToken,
                    AccessExpiresAt = DateTime.UtcNow.AddDays(60),
                    Scopes = new[] { "pages_manage_posts" },
                }
            };
        }

        protected override async Task<SocialPublishResult> PublishLiveAsync(SocialPublishRequest request, string caption, CancellationToken ct)
        {
            var url = $"https://graph.facebook.com/v22.0/{Uri.EscapeDataString(request.ExternalAccountId)}/feed";
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["message"] = caption,
                ["access_token"] = request.AccessToken,
            });
            var (status, body) = await SendAsync(new HttpRequestMessage(HttpMethod.Post, url) { Content = content }, ct);
            if (status >= 400) return ClassifyHttp(status, body);
            var id = JsonString(body, "id") ?? "";
            return new SocialPublishResult
            {
                success = true,
                external_post_id = id,
                permalink = string.IsNullOrEmpty(id) ? null : $"https://facebook.com/{id}",
                http_status = status,
                response_excerpt = Truncate(body, 400),
            };
        }
    }

    public class InstagramAdapter : SocialNetworkAdapterBase
    {
        public InstagramAdapter(HttpClient http, IOptions<ApplicationEnvironment> settings, ILogger<InstagramAdapter> logger)
            : base(http, settings, logger) { }

        public override string Network => SocialNetworks.Instagram;
        public override bool SupportsLiveOAuth =>
            !string.IsNullOrWhiteSpace(Config.meta_app_id) && !string.IsNullOrWhiteSpace(Config.meta_app_secret);

        public override string BuildAuthorizeUrl(string state, string redirectUri)
        {
            var scopes = "instagram_basic,instagram_content_publish,pages_show_list,pages_read_engagement,business_management";
            return "https://www.facebook.com/v22.0/dialog/oauth" +
                   $"?client_id={Uri.EscapeDataString(Config.meta_app_id)}" +
                   $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
                   $"&state={Uri.EscapeDataString(state)}" +
                   $"&scope={Uri.EscapeDataString(scopes)}" +
                   "&response_type=code";
        }

        public override async Task<SocialOAuthExchangeResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken ct)
        {
            var fb = new FacebookPageAdapter(Http, Options.Create(new ApplicationEnvironment { salespilot = Config }), Logger as ILogger<FacebookPageAdapter> ?? new LoggerFactory().CreateLogger<FacebookPageAdapter>());
            // Reuse Meta token exchange, then resolve IG business account from the Page.
            var tokenUrl = "https://graph.facebook.com/v22.0/oauth/access_token" +
                           $"?client_id={Uri.EscapeDataString(Config.meta_app_id)}" +
                           $"&client_secret={Uri.EscapeDataString(Config.meta_app_secret)}" +
                           $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
                           $"&code={Uri.EscapeDataString(code)}";
            var (status, body) = await SendAsync(new HttpRequestMessage(HttpMethod.Get, tokenUrl), ct);
            if (status >= 400) throw new Exception("Instagram token exchange failed.");
            var userToken = JsonString(body, "access_token") ?? "";
            var pagesUrl = $"https://graph.facebook.com/v22.0/me/accounts?fields=id,name,access_token,instagram_business_account&access_token={Uri.EscapeDataString(userToken)}";
            var (pStatus, pBody) = await SendAsync(new HttpRequestMessage(HttpMethod.Get, pagesUrl), ct);
            if (pStatus >= 400) throw new Exception("Instagram business account lookup failed.");
            using var doc = JsonDocument.Parse(pBody);
            foreach (var page in doc.RootElement.GetProperty("data").EnumerateArray())
            {
                if (!page.TryGetProperty("instagram_business_account", out var ig)) continue;
                var igId = ig.GetProperty("id").GetString() ?? "";
                var pageToken = page.GetProperty("access_token").GetString() ?? userToken;
                return new SocialOAuthExchangeResult
                {
                    ExternalId = igId,
                    DisplayName = page.TryGetProperty("name", out var n) ? n.GetString() ?? "Instagram" : "Instagram",
                    Handle = "",
                    Tokens = new SocialTokenSet
                    {
                        AccessToken = pageToken,
                        AccessExpiresAt = DateTime.UtcNow.AddDays(60),
                        Scopes = new[] { "instagram_content_publish" },
                    }
                };
            }
            throw new Exception("No Instagram Business or Creator account is linked to the selected Facebook Page.");
        }

        protected override async Task<SocialPublishResult> PublishLiveAsync(SocialPublishRequest request, string caption, CancellationToken ct)
        {
            var mediaUrl = request.Media.FirstOrDefault()?.public_url ?? "";
            if (string.IsNullOrWhiteSpace(mediaUrl) || mediaUrl.Contains("/api/Files/", StringComparison.OrdinalIgnoreCase))
            {
                return Fail(SocialErrorClasses.Validation, "public_media_url",
                    "Instagram requires a publicly reachable media URL. Enable S3 (or another public host) for social media assets.",
                    400, mediaUrl);
            }

            string containerId = request.ContainerId ?? "";
            if (string.IsNullOrWhiteSpace(containerId))
            {
                var createUrl = $"https://graph.facebook.com/v22.0/{Uri.EscapeDataString(request.ExternalAccountId)}/media";
                using var createContent = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["image_url"] = mediaUrl,
                    ["caption"] = caption,
                    ["access_token"] = request.AccessToken,
                });
                var (cStatus, cBody) = await SendAsync(new HttpRequestMessage(HttpMethod.Post, createUrl) { Content = createContent }, ct);
                if (cStatus >= 400) return ClassifyHttp(cStatus, cBody);
                containerId = JsonString(cBody, "id") ?? "";
            }

            var publishUrl = $"https://graph.facebook.com/v22.0/{Uri.EscapeDataString(request.ExternalAccountId)}/media_publish";
            using var publishContent = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["creation_id"] = containerId,
                ["access_token"] = request.AccessToken,
            });
            var (status, body) = await SendAsync(new HttpRequestMessage(HttpMethod.Post, publishUrl) { Content = publishContent }, ct);
            if (status >= 400)
            {
                var fail = ClassifyHttp(status, body);
                fail.container_id = containerId;
                return fail;
            }
            var id = JsonString(body, "id") ?? "";
            return new SocialPublishResult
            {
                success = true,
                external_post_id = id,
                container_id = containerId,
                permalink = string.IsNullOrEmpty(id) ? null : $"https://instagram.com/p/{id}",
                http_status = status,
                response_excerpt = Truncate(body, 400),
            };
        }
    }

    public class LinkedInAdapter : SocialNetworkAdapterBase
    {
        public LinkedInAdapter(HttpClient http, IOptions<ApplicationEnvironment> settings, ILogger<LinkedInAdapter> logger)
            : base(http, settings, logger) { }

        public override string Network => SocialNetworks.LinkedIn;
        public override bool SupportsLiveOAuth =>
            !string.IsNullOrWhiteSpace(Config.linkedin_client_id) && !string.IsNullOrWhiteSpace(Config.linkedin_client_secret);

        public override string BuildAuthorizeUrl(string state, string redirectUri)
        {
            var scopes = "openid profile w_member_social";
            return "https://www.linkedin.com/oauth/v2/authorization?response_type=code" +
                   $"&client_id={Uri.EscapeDataString(Config.linkedin_client_id)}" +
                   $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
                   $"&state={Uri.EscapeDataString(state)}" +
                   $"&scope={Uri.EscapeDataString(scopes)}";
        }

        public override async Task<SocialOAuthExchangeResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken ct)
        {
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["redirect_uri"] = redirectUri,
                ["client_id"] = Config.linkedin_client_id,
                ["client_secret"] = Config.linkedin_client_secret,
            });
            var (status, body) = await SendAsync(new HttpRequestMessage(HttpMethod.Post, "https://www.linkedin.com/oauth/v2/accessToken") { Content = content }, ct);
            if (status >= 400) throw new Exception("LinkedIn token exchange failed.");
            var access = JsonString(body, "access_token") ?? "";
            var refresh = JsonString(body, "refresh_token");
            var req = new HttpRequestMessage(HttpMethod.Get, "https://api.linkedin.com/v2/userinfo");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
            var (uStatus, uBody) = await SendAsync(req, ct);
            if (uStatus >= 400) throw new Exception("LinkedIn profile lookup failed.");
            return new SocialOAuthExchangeResult
            {
                ExternalId = JsonString(uBody, "sub") ?? "",
                DisplayName = JsonString(uBody, "name") ?? "LinkedIn",
                Handle = JsonString(uBody, "email") ?? "",
                AvatarUrl = JsonString(uBody, "picture") ?? "",
                Tokens = new SocialTokenSet
                {
                    AccessToken = access,
                    RefreshToken = refresh,
                    AccessExpiresAt = DateTime.UtcNow.AddDays(60),
                    Scopes = new[] { "w_member_social" },
                }
            };
        }

        public override async Task<SocialTokenSet> RefreshAsync(SocialTokenSet current, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(current.RefreshToken) || !SupportsLiveOAuth)
                return current;
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = current.RefreshToken!,
                ["client_id"] = Config.linkedin_client_id,
                ["client_secret"] = Config.linkedin_client_secret,
            });
            var (status, body) = await SendAsync(new HttpRequestMessage(HttpMethod.Post, "https://www.linkedin.com/oauth/v2/accessToken") { Content = content }, ct);
            if (status >= 400) throw new Exception("LinkedIn token refresh failed.");
            current.AccessToken = JsonString(body, "access_token") ?? current.AccessToken;
            current.RefreshToken = JsonString(body, "refresh_token") ?? current.RefreshToken;
            current.AccessExpiresAt = DateTime.UtcNow.AddDays(60);
            return current;
        }

        protected override async Task<SocialPublishResult> PublishLiveAsync(SocialPublishRequest request, string caption, CancellationToken ct)
        {
            var author = request.ExternalAccountId.StartsWith("urn:", StringComparison.Ordinal)
                ? request.ExternalAccountId
                : $"urn:li:person:{request.ExternalAccountId}";
            var payload = JsonSerializer.Serialize(new
            {
                author,
                commentary = caption,
                visibility = "PUBLIC",
                distribution = new { feedDistribution = "MAIN_FEED", targetEntities = Array.Empty<object>(), thirdPartyDistributionChannels = Array.Empty<object>() },
                lifecycleState = "PUBLISHED",
                isReshareDisabledByAuthor = false,
            });
            var req = new HttpRequestMessage(HttpMethod.Post, "https://api.linkedin.com/rest/posts")
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json"),
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", request.AccessToken);
            req.Headers.TryAddWithoutValidation("Linkedin-Version", string.IsNullOrWhiteSpace(Config.linkedin_version) ? "202411" : Config.linkedin_version);
            req.Headers.TryAddWithoutValidation("X-Restli-Protocol-Version", "2.0.0");
            using var resp = await Http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            var status = (int)resp.StatusCode;
            if (status >= 400) return ClassifyHttp(status, body);
            var id = resp.Headers.TryGetValues("x-restli-id", out var vals) ? vals.FirstOrDefault() : JsonString(body, "id");
            return new SocialPublishResult
            {
                success = true,
                external_post_id = id,
                permalink = string.IsNullOrEmpty(id) ? null : $"https://www.linkedin.com/feed/update/{id}",
                http_status = status,
                response_excerpt = Truncate(body, 400),
            };
        }
    }

    public class ThreadsAdapter : SocialNetworkAdapterBase
    {
        public ThreadsAdapter(HttpClient http, IOptions<ApplicationEnvironment> settings, ILogger<ThreadsAdapter> logger)
            : base(http, settings, logger) { }

        public override string Network => SocialNetworks.Threads;
        public override bool SupportsLiveOAuth =>
            !string.IsNullOrWhiteSpace(Config.meta_app_id) && !string.IsNullOrWhiteSpace(Config.meta_app_secret);

        public override string BuildAuthorizeUrl(string state, string redirectUri)
        {
            var scopes = "threads_basic,threads_content_publish";
            return "https://threads.net/oauth/authorize" +
                   $"?client_id={Uri.EscapeDataString(Config.meta_app_id)}" +
                   $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
                   $"&scope={Uri.EscapeDataString(scopes)}" +
                   $"&response_type=code&state={Uri.EscapeDataString(state)}";
        }

        public override async Task<SocialOAuthExchangeResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken ct)
        {
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = Config.meta_app_id,
                ["client_secret"] = Config.meta_app_secret,
                ["grant_type"] = "authorization_code",
                ["redirect_uri"] = redirectUri,
                ["code"] = code,
            });
            var (status, body) = await SendAsync(new HttpRequestMessage(HttpMethod.Post, "https://graph.threads.net/oauth/access_token") { Content = content }, ct);
            if (status >= 400) throw new Exception("Threads token exchange failed.");
            var access = JsonString(body, "access_token") ?? "";
            var userId = JsonString(body, "user_id") ?? "";
            return new SocialOAuthExchangeResult
            {
                ExternalId = userId,
                DisplayName = "Threads",
                Handle = userId,
                Tokens = new SocialTokenSet
                {
                    AccessToken = access,
                    AccessExpiresAt = DateTime.UtcNow.AddDays(60),
                    Scopes = new[] { "threads_content_publish" },
                }
            };
        }

        protected override async Task<SocialPublishResult> PublishLiveAsync(SocialPublishRequest request, string caption, CancellationToken ct)
        {
            string containerId = request.ContainerId ?? "";
            if (string.IsNullOrWhiteSpace(containerId))
            {
                var createUrl = $"https://graph.threads.net/v1.0/{Uri.EscapeDataString(request.ExternalAccountId)}/threads";
                using var createContent = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["media_type"] = "TEXT",
                    ["text"] = caption,
                    ["access_token"] = request.AccessToken,
                });
                var (cStatus, cBody) = await SendAsync(new HttpRequestMessage(HttpMethod.Post, createUrl) { Content = createContent }, ct);
                if (cStatus >= 400) return ClassifyHttp(cStatus, cBody);
                containerId = JsonString(cBody, "id") ?? "";
            }

            var publishUrl = $"https://graph.threads.net/v1.0/{Uri.EscapeDataString(request.ExternalAccountId)}/threads_publish";
            using var publishContent = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["creation_id"] = containerId,
                ["access_token"] = request.AccessToken,
            });
            var (status, body) = await SendAsync(new HttpRequestMessage(HttpMethod.Post, publishUrl) { Content = publishContent }, ct);
            if (status >= 400)
            {
                var fail = ClassifyHttp(status, body);
                fail.container_id = containerId;
                return fail;
            }
            var id = JsonString(body, "id") ?? "";
            return new SocialPublishResult
            {
                success = true,
                external_post_id = id,
                container_id = containerId,
                permalink = string.IsNullOrEmpty(id) ? null : $"https://www.threads.net/post/{id}",
                http_status = status,
                response_excerpt = Truncate(body, 400),
            };
        }
    }

    public class BlueskyAdapter : SocialNetworkAdapterBase
    {
        public BlueskyAdapter(HttpClient http, IOptions<ApplicationEnvironment> settings, ILogger<BlueskyAdapter> logger)
            : base(http, settings, logger) { }

        public override string Network => SocialNetworks.Bluesky;
        public override bool SupportsLiveOAuth => true;

        public override async Task<SocialOAuthExchangeResult> ConnectBlueskyAsync(string identifier, string appPassword, CancellationToken ct)
        {
            var payload = JsonSerializer.Serialize(new { identifier, password = appPassword });
            var (status, body) = await SendAsync(new HttpRequestMessage(HttpMethod.Post, "https://bsky.social/xrpc/com.atproto.server.createSession")
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json"),
            }, ct);
            if (status >= 400) throw new Exception("Bluesky login failed. Check the handle and app password.");
            return new SocialOAuthExchangeResult
            {
                ExternalId = JsonString(body, "did") ?? identifier,
                DisplayName = JsonString(body, "handle") ?? identifier,
                Handle = JsonString(body, "handle") ?? identifier,
                Tokens = new SocialTokenSet
                {
                    AccessToken = JsonString(body, "accessJwt") ?? "",
                    RefreshToken = JsonString(body, "refreshJwt"),
                    AccessExpiresAt = DateTime.UtcNow.AddHours(2),
                    Scopes = new[] { "atproto" },
                }
            };
        }

        public override async Task<SocialTokenSet> RefreshAsync(SocialTokenSet current, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(current.RefreshToken) || current.RefreshToken.StartsWith("sandbox", StringComparison.Ordinal))
                return current;
            var req = new HttpRequestMessage(HttpMethod.Post, "https://bsky.social/xrpc/com.atproto.server.refreshSession");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", current.RefreshToken);
            var (status, body) = await SendAsync(req, ct);
            if (status >= 400) throw new Exception("Bluesky session refresh failed.");
            current.AccessToken = JsonString(body, "accessJwt") ?? current.AccessToken;
            current.RefreshToken = JsonString(body, "refreshJwt") ?? current.RefreshToken;
            current.AccessExpiresAt = DateTime.UtcNow.AddHours(2);
            return current;
        }

        protected override async Task<SocialPublishResult> PublishLiveAsync(SocialPublishRequest request, string caption, CancellationToken ct)
        {
            var facets = BuildFacets(caption);
            var record = new Dictionary<string, object?>
            {
                ["$type"] = "app.bsky.feed.post",
                ["text"] = caption,
                ["createdAt"] = DateTime.UtcNow.ToString("o"),
            };
            if (facets.Count > 0) record["facets"] = facets;
            var payload = JsonSerializer.Serialize(new
            {
                repo = request.ExternalAccountId,
                collection = "app.bsky.feed.post",
                record,
            });
            var req = new HttpRequestMessage(HttpMethod.Post, "https://bsky.social/xrpc/com.atproto.repo.createRecord")
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json"),
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", request.AccessToken);
            var (status, body) = await SendAsync(req, ct);
            if (status >= 400) return ClassifyHttp(status, body);
            var uri = JsonString(body, "uri") ?? "";
            return new SocialPublishResult
            {
                success = true,
                external_post_id = uri,
                permalink = string.IsNullOrEmpty(uri) ? null : $"https://bsky.app/profile/{request.ExternalAccountId}/post/{uri.Split('/').Last()}",
                http_status = status,
                response_excerpt = Truncate(body, 400),
            };
        }

        public static List<object> BuildFacets(string text)
        {
            var facets = new List<object>();
            foreach (Match match in Regex.Matches(text ?? "", @"https?://[^\s]+"))
            {
                var start = Encoding.UTF8.GetByteCount(text![..match.Index]);
                var end = start + Encoding.UTF8.GetByteCount(match.Value);
                facets.Add(new
                {
                    index = new { byteStart = start, byteEnd = end },
                    features = new[] { new { dict = "app.bsky.richtext.facet#link", uri = match.Value } }
                    .Select(f => new Dictionary<string, string> { ["$type"] = "app.bsky.richtext.facet#link", ["uri"] = match.Value })
                    .ToArray(),
                });
            }
            return facets;
        }
    }

    public class SocialAdapterRegistry
    {
        private readonly Dictionary<string, ISocialNetworkAdapter> _adapters;

        public SocialAdapterRegistry(IEnumerable<ISocialNetworkAdapter> adapters)
        {
            _adapters = adapters.ToDictionary(a => a.Network, StringComparer.OrdinalIgnoreCase);
        }

        public ISocialNetworkAdapter Get(string network)
        {
            if (_adapters.TryGetValue(network ?? "", out var adapter))
                return adapter;
            throw new Exception($"No social adapter is registered for '{network}'.");
        }

        public IReadOnlyCollection<ISocialNetworkAdapter> All => _adapters.Values;
    }
}
