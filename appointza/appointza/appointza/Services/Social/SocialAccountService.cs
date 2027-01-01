using System.Data.Common;
using System.Text.Json;
using appointza.Models;
using appointza.Utils;
using Microsoft.Extensions.Options;

namespace appointza.Services
{
    public class SocialAccountService
    {
        private readonly IDbProvider _dbProvider;
        private readonly RequestState _requestState;
        private readonly SocialTokenVault _vault;
        private readonly SocialOAuthState _oauthState;
        private readonly SocialAdapterRegistry _adapters;
        private readonly ApplicationEnvironment _settings;
        private readonly ILogger<SocialAccountService> _logger;

        public SocialAccountService(
            IDbProvider dbProvider,
            RequestState requestState,
            SocialTokenVault vault,
            SocialOAuthState oauthState,
            SocialAdapterRegistry adapters,
            IOptions<ApplicationEnvironment> settings,
            ILogger<SocialAccountService> logger)
        {
            _dbProvider = dbProvider;
            _requestState = requestState;
            _vault = vault;
            _oauthState = oauthState;
            _adapters = adapters;
            _settings = settings.Value;
            _logger = logger;
        }

        public async Task<List<SocialAccountDto>> ListAsync()
        {
            SocialAccess.Require(_requestState.usercontext, SocialAction.View);
            using var db = await OpenAsync();
            var orgId = await ResolveOrgIdAsync(db);
            return await ListInternalAsync(db, orgId);
        }

        public async Task<SocialOAuthStartRes> StartOAuthAsync(SocialOAuthStartReq req)
        {
            SocialAccess.Require(_requestState.usercontext, SocialAction.ManageAccounts);
            _vault.EnsureConfigured();
            var network = (req.network ?? "").Trim().ToLowerInvariant();
            if (!SocialNetworks.IsPhase1(network) || network == SocialNetworks.Bluesky)
                throw new Exception("Start OAuth is available for Facebook Pages, Instagram, LinkedIn, and Threads.");

            using var db = await OpenAsync();
            var orgId = await ResolveOrgIdAsync(db);
            var adapter = _adapters.Get(network);
            var redirect = ResolveRedirectUri(req.redirect_uri);
            var state = _oauthState.Sign(new SocialOAuthStatePayload
            {
                organisation_id = orgId,
                user_id = _requestState.usercontext.userid,
                network = network,
                nonce = Guid.NewGuid().ToString("N"),
                exp = DateTimeOffset.UtcNow.AddMinutes(15).ToUnixTimeSeconds(),
                redirect_uri = redirect,
            });

            if (!adapter.SupportsLiveOAuth || SandboxForced())
            {
                return new SocialOAuthStartRes
                {
                    network = network,
                    state = state,
                    sandbox = true,
                    authorize_url = "",
                    message = "OAuth client credentials are not configured. Use sandbox connect for local testing.",
                };
            }

            return new SocialOAuthStartRes
            {
                network = network,
                state = state,
                sandbox = false,
                authorize_url = adapter.BuildAuthorizeUrl(state, redirect),
            };
        }

        public async Task<SocialAccountDto> CompleteOAuthAsync(string code, string state)
        {
            var payload = _oauthState.Verify(state);
            _vault.EnsureConfigured();
            using var db = await OpenAsync();
            var adapter = _adapters.Get(payload.network);
            SocialOAuthExchangeResult exchanged;
            if (!adapter.SupportsLiveOAuth || SandboxForced() || string.Equals(code, "sandbox", StringComparison.OrdinalIgnoreCase))
            {
                exchanged = new SocialOAuthExchangeResult
                {
                    ExternalId = $"sandbox-{payload.network}-{payload.organisation_id}",
                    DisplayName = $"Sandbox {payload.network}",
                    Handle = $"sandbox_{payload.network}",
                    Tokens = new SocialTokenSet
                    {
                        AccessToken = $"sandbox:{payload.network}:{payload.organisation_id}",
                        RefreshToken = "sandbox-refresh",
                        AccessExpiresAt = DateTime.UtcNow.AddDays(60),
                        Scopes = new[] { "sandbox" },
                    }
                };
            }
            else
            {
                exchanged = await adapter.ExchangeCodeAsync(code, payload.redirect_uri, CancellationToken.None);
            }

            return await UpsertAccountAsync(db, payload.organisation_id, payload.user_id, payload.network, exchanged);
        }

        public async Task<SocialAccountDto> ConnectBlueskyAsync(SocialBlueskyConnectReq req)
        {
            SocialAccess.Require(_requestState.usercontext, SocialAction.ManageAccounts);
            _vault.EnsureConfigured();
            using var db = await OpenAsync();
            var orgId = await ResolveOrgIdAsync(db);
            SocialOAuthExchangeResult exchanged;
            if (SandboxForced() || string.IsNullOrWhiteSpace(req.app_password) || req.app_password == "sandbox")
            {
                exchanged = new SocialOAuthExchangeResult
                {
                    ExternalId = string.IsNullOrWhiteSpace(req.identifier) ? $"sandbox-bluesky-{orgId}" : req.identifier.Trim(),
                    DisplayName = string.IsNullOrWhiteSpace(req.identifier) ? "Sandbox Bluesky" : req.identifier.Trim(),
                    Handle = req.identifier?.Trim() ?? "sandbox.bsky.social",
                    Tokens = new SocialTokenSet
                    {
                        AccessToken = $"sandbox:bluesky:{orgId}",
                        RefreshToken = "sandbox-refresh",
                        AccessExpiresAt = DateTime.UtcNow.AddHours(2),
                        Scopes = new[] { "sandbox" },
                    }
                };
            }
            else
            {
                exchanged = await _adapters.Get(SocialNetworks.Bluesky)
                    .ConnectBlueskyAsync(req.identifier.Trim(), req.app_password, CancellationToken.None);
            }
            return await UpsertAccountAsync(db, orgId, _requestState.usercontext.userid, SocialNetworks.Bluesky, exchanged);
        }

        public async Task<SocialAccountDto> SandboxConnectAsync(SocialSandboxConnectReq req)
        {
            SocialAccess.Require(_requestState.usercontext, SocialAction.ManageAccounts);
            _vault.EnsureConfigured();
            var network = (req.network ?? "").Trim().ToLowerInvariant();
            if (!SocialNetworks.IsPhase1(network))
                throw new Exception("Sandbox connect is limited to Phase 1 networks.");
            using var db = await OpenAsync();
            var orgId = await ResolveOrgIdAsync(db);
            var exchanged = new SocialOAuthExchangeResult
            {
                ExternalId = $"sandbox-{network}-{orgId}",
                DisplayName = string.IsNullOrWhiteSpace(req.display_name) ? $"Sandbox {network}" : req.display_name!,
                Handle = string.IsNullOrWhiteSpace(req.handle) ? $"sandbox_{network}" : req.handle!,
                Tokens = new SocialTokenSet
                {
                    AccessToken = $"sandbox:{network}:{orgId}",
                    RefreshToken = "sandbox-refresh",
                    AccessExpiresAt = DateTime.UtcNow.AddDays(30),
                    Scopes = new[] { "sandbox" },
                }
            };
            return await UpsertAccountAsync(db, orgId, _requestState.usercontext.userid, network, exchanged);
        }

        public async Task DisconnectAsync(Guid id)
        {
            SocialAccess.Require(_requestState.usercontext, SocialAction.ManageAccounts);
            using var db = await OpenAsync();
            var orgId = await ResolveOrgIdAsync(db);
            using var cmd = db.GetCommand(@"
                UPDATE social_accounts
                SET status = @status, updated_at = @now
                WHERE id = @id AND organisation_id = @org;");
            db.AddParameter(cmd, "status", DbTypes.Types.String).Value = SocialAccountStatuses.Revoked;
            db.AddParameter(cmd, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = id;
            db.AddParameter(cmd, "org", DbTypes.Types.Long).Value = orgId;
            var n = await db.ExecuteNonQuery(cmd);
            if (n <= 0) throw new Exception("Social account not found.");

            using var tok = db.GetCommand("DELETE FROM social_oauth_tokens WHERE social_account_id = @id;");
            db.AddParameter(tok, "id", DbTypes.Types.Uuid).Value = id;
            await db.ExecuteNonQuery(tok);
        }

        public async Task<SocialAccountDto> ToggleAsync(Guid id, bool enabled)
        {
            SocialAccess.Require(_requestState.usercontext, SocialAction.ManageAccounts);
            using var db = await OpenAsync();
            var orgId = await ResolveOrgIdAsync(db);
            using var cmd = db.GetCommand(@"
                UPDATE social_accounts
                SET status = @status, updated_at = @now
                WHERE id = @id AND organisation_id = @org AND status <> @revoked;");
            db.AddParameter(cmd, "status", DbTypes.Types.String).Value = enabled ? SocialAccountStatuses.Connected : SocialAccountStatuses.Disabled;
            db.AddParameter(cmd, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = id;
            db.AddParameter(cmd, "org", DbTypes.Types.Long).Value = orgId;
            db.AddParameter(cmd, "revoked", DbTypes.Types.String).Value = SocialAccountStatuses.Revoked;
            await db.ExecuteNonQuery(cmd);
            return (await ListInternalAsync(db, orgId)).First(a => a.id == id);
        }

        public async Task<SocialAccountDto> HealthCheckAsync(Guid id)
        {
            SocialAccess.Require(_requestState.usercontext, SocialAction.View);
            using var db = await OpenAsync();
            var orgId = await ResolveOrgIdAsync(db);
            var account = (await ListInternalAsync(db, orgId)).FirstOrDefault(a => a.id == id)
                          ?? throw new Exception("Social account not found.");
            var tokens = await LoadTokensAsync(db, id);
            var ok = tokens != null && await _adapters.Get(account.network)
                .HealthCheckAsync(tokens.AccessToken, account.external_id, CancellationToken.None);
            using var cmd = db.GetCommand(@"
                UPDATE social_accounts
                SET status = @status, last_synced_at = @now, updated_at = @now
                WHERE id = @id AND organisation_id = @org;");
            db.AddParameter(cmd, "status", DbTypes.Types.String).Value =
                ok ? (account.status == SocialAccountStatuses.Disabled ? account.status : SocialAccountStatuses.Connected)
                   : SocialAccountStatuses.NeedsReconnect;
            db.AddParameter(cmd, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = id;
            db.AddParameter(cmd, "org", DbTypes.Types.Long).Value = orgId;
            await db.ExecuteNonQuery(cmd);
            return (await ListInternalAsync(db, orgId)).First(a => a.id == id);
        }

        public async Task<SocialBookingLinksDto> BookingLinksAsync()
        {
            SocialAccess.Require(_requestState.usercontext, SocialAction.View);
            using var db = await OpenAsync();
            var orgId = await ResolveOrgIdAsync(db);
            var dto = new SocialBookingLinksDto();
            using (var cmd = db.GetCommand(@"
                SELECT customurl, name
                FROM organisationlocation
                WHERE organisationid = @org
                ORDER BY id ASC
                LIMIT 1;"))
            {
                db.AddParameter(cmd, "org", DbTypes.Types.Long).Value = orgId;
                using var reader = await db.Execute(cmd);
                if (await reader.ReadAsync())
                {
                    var slug = reader["customurl"] == DBNull.Value ? "" : reader["customurl"]?.ToString()?.Trim() ?? "";
                    dto.slug = slug;
                    dto.booking_url = string.IsNullOrWhiteSpace(slug) ? "" : $"https://{slug}.appointza.com";
                }
            }

            if (!string.IsNullOrWhiteSpace(dto.booking_url))
            {
                dto.promo_links.Add(new SocialPromoLinkDto { kind = "booking", label = "Booking page", url = dto.booking_url });
            }

            using (var cmd = db.GetCommand(@"
                SELECT id, servicename FROM organisationservices
                WHERE organisationid = @org AND COALESCE(isactive, true) = true
                ORDER BY id DESC LIMIT 8;"))
            {
                db.AddParameter(cmd, "org", DbTypes.Types.Long).Value = orgId;
                try
                {
                    using var reader = await db.Execute(cmd);
                    while (await reader.ReadAsync())
                    {
                        var name = reader["servicename"]?.ToString() ?? "Service";
                        dto.promo_links.Add(new SocialPromoLinkDto
                        {
                            kind = "service",
                            label = name,
                            url = dto.booking_url,
                        });
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogInformation(ex, "Service promo links unavailable");
                }
            }

            using (var cmd = db.GetCommand(@"
                SELECT id, event_name FROM events
                WHERE organisation_id = @org AND COALESCE(status, 'active') = 'active'
                ORDER BY id DESC LIMIT 8;"))
            {
                db.AddParameter(cmd, "org", DbTypes.Types.Long).Value = orgId;
                try
                {
                    using var reader = await db.Execute(cmd);
                    while (await reader.ReadAsync())
                    {
                        var id = Convert.ToInt64(reader["id"]);
                        var name = reader["event_name"]?.ToString() ?? "Event";
                        dto.promo_links.Add(new SocialPromoLinkDto
                        {
                            kind = "event",
                            label = name,
                            url = $"/user/events/{id}/book",
                        });
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogInformation(ex, "Event promo links unavailable");
                }
            }

            return dto;
        }

        internal async Task<long> ResolveOrgIdAsync(IDb db)
        {
            var ctx = _requestState.usercontext;
            if (ctx.organisationid > 0)
                return ctx.organisationid;
            if (ctx.organisationlocationid > 0)
            {
                using var cmd = db.GetCommand("SELECT organisationid FROM organisationlocation WHERE id = @id LIMIT 1;");
                db.AddParameter(cmd, "id", DbTypes.Types.Long).Value = ctx.organisationlocationid;
                using var reader = await db.Execute(cmd);
                if (await reader.ReadAsync() && reader["organisationid"] != DBNull.Value)
                    return Convert.ToInt64(reader["organisationid"]);
            }
            throw new UnauthorizedAccessException("Organisation is required.");
        }

        internal async Task<IDb> OpenAsync()
        {
            var db = await _dbProvider.GetDb();
            await db.Connect();
            await SocialSchemaBootstrap.EnsureAsync(db);
            return db;
        }

        private async Task<List<SocialAccountDto>> ListInternalAsync(IDb db, long orgId)
        {
            using var cmd = db.GetCommand(@"
                SELECT a.*, t.access_expires_at, t.refresh_expires_at, t.scopes
                FROM social_accounts a
                LEFT JOIN social_oauth_tokens t ON t.social_account_id = a.id
                WHERE a.organisation_id = @org AND a.status <> @revoked
                ORDER BY a.network, a.display_name;");
            db.AddParameter(cmd, "org", DbTypes.Types.Long).Value = orgId;
            db.AddParameter(cmd, "revoked", DbTypes.Types.String).Value = SocialAccountStatuses.Revoked;
            var list = new List<SocialAccountDto>();
            using var reader = await db.Execute(cmd);
            while (await reader.ReadAsync())
                list.Add(ReadAccount(reader));
            return list;
        }

        private async Task<SocialAccountDto> UpsertAccountAsync(
            IDb db, long orgId, long userId, string network, SocialOAuthExchangeResult exchanged)
        {
            Guid accountId;
            using (var find = db.GetCommand(@"
                SELECT id FROM social_accounts
                WHERE organisation_id = @org AND network = @network AND external_id = @ext
                LIMIT 1;"))
            {
                db.AddParameter(find, "org", DbTypes.Types.Long).Value = orgId;
                db.AddParameter(find, "network", DbTypes.Types.String).Value = network;
                db.AddParameter(find, "ext", DbTypes.Types.String).Value = exchanged.ExternalId;
                using var reader = await db.Execute(find);
                if (await reader.ReadAsync())
                    accountId = (Guid)reader["id"];
                else
                    accountId = Guid.NewGuid();
            }

            using (var upsert = db.GetCommand(@"
                INSERT INTO social_accounts (
                    id, organisation_id, network, external_id, display_name, handle, avatar_url,
                    status, connected_by_user_id, last_synced_at, created_at, updated_at)
                VALUES (@id, @org, @network, @ext, @name, @handle, @avatar, @status, @user, @now, @now, @now)
                ON CONFLICT (organisation_id, network, external_id) DO UPDATE SET
                    display_name = EXCLUDED.display_name,
                    handle = EXCLUDED.handle,
                    avatar_url = EXCLUDED.avatar_url,
                    status = @status,
                    connected_by_user_id = EXCLUDED.connected_by_user_id,
                    last_synced_at = EXCLUDED.last_synced_at,
                    updated_at = EXCLUDED.updated_at
                RETURNING id;"))
            {
                db.AddParameter(upsert, "id", DbTypes.Types.Uuid).Value = accountId;
                db.AddParameter(upsert, "org", DbTypes.Types.Long).Value = orgId;
                db.AddParameter(upsert, "network", DbTypes.Types.String).Value = network;
                db.AddParameter(upsert, "ext", DbTypes.Types.String).Value = exchanged.ExternalId;
                db.AddParameter(upsert, "name", DbTypes.Types.String).Value = exchanged.DisplayName ?? "";
                db.AddParameter(upsert, "handle", DbTypes.Types.String).Value = exchanged.Handle ?? "";
                db.AddParameter(upsert, "avatar", DbTypes.Types.String).Value = exchanged.AvatarUrl ?? "";
                db.AddParameter(upsert, "status", DbTypes.Types.String).Value = SocialAccountStatuses.Connected;
                db.AddParameter(upsert, "user", DbTypes.Types.Long).Value = userId;
                db.AddParameter(upsert, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                using var reader = await db.Execute(upsert);
                if (await reader.ReadAsync())
                    accountId = (Guid)reader["id"];
            }

            var enc = _vault.Encrypt(exchanged.Tokens.AccessToken, exchanged.Tokens.RefreshToken);
            using (var tok = db.GetCommand(@"
                INSERT INTO social_oauth_tokens (
                    social_account_id, access_token_enc, refresh_token_enc, dek_wrapped, scopes,
                    access_expires_at, refresh_expires_at, rotated_at, created_at, updated_at)
                VALUES (
                    @account, @access, @refresh, @dek,
                    ARRAY(SELECT jsonb_array_elements_text(@scopes::jsonb)),
                    @aexp, @rexp, @now, @now, @now)
                ON CONFLICT (social_account_id) DO UPDATE SET
                    access_token_enc = EXCLUDED.access_token_enc,
                    refresh_token_enc = EXCLUDED.refresh_token_enc,
                    dek_wrapped = EXCLUDED.dek_wrapped,
                    scopes = EXCLUDED.scopes,
                    access_expires_at = EXCLUDED.access_expires_at,
                    refresh_expires_at = EXCLUDED.refresh_expires_at,
                    rotated_at = EXCLUDED.rotated_at,
                    last_refresh_error = NULL,
                    updated_at = EXCLUDED.updated_at;"))
            {
                db.AddParameter(tok, "account", DbTypes.Types.Uuid).Value = accountId;
                db.AddParameter(tok, "access", DbTypes.Types.ByteArray).Value = enc.AccessTokenEnc;
                db.AddParameter(tok, "refresh", DbTypes.Types.ByteArray).Value = (object?)enc.RefreshTokenEnc ?? DBNull.Value;
                db.AddParameter(tok, "dek", DbTypes.Types.ByteArray).Value = enc.DekWrapped;
                db.AddParameter(tok, "scopes", DbTypes.Types.Json).Value = JsonSerializer.Serialize(exchanged.Tokens.Scopes ?? Array.Empty<string>());
                db.AddParameter(tok, "aexp", DbTypes.Types.DateTime).Value = (object?)exchanged.Tokens.AccessExpiresAt ?? DBNull.Value;
                db.AddParameter(tok, "rexp", DbTypes.Types.DateTime).Value = (object?)exchanged.Tokens.RefreshExpiresAt ?? DBNull.Value;
                db.AddParameter(tok, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                await db.ExecuteNonQuery(tok);
            }

            return (await ListInternalAsync(db, orgId)).First(a => a.id == accountId);
        }

        internal async Task<SocialTokenSet?> LoadTokensAsync(IDb db, Guid accountId)
        {
            using var cmd = db.GetCommand(@"
                SELECT access_token_enc, refresh_token_enc, dek_wrapped, scopes, access_expires_at, refresh_expires_at
                FROM social_oauth_tokens WHERE social_account_id = @id LIMIT 1;");
            db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = accountId;
            using var reader = await db.Execute(cmd);
            if (!await reader.ReadAsync()) return null;
            var access = (byte[])reader["access_token_enc"];
            var refresh = reader["refresh_token_enc"] == DBNull.Value ? null : (byte[])reader["refresh_token_enc"];
            var dek = (byte[])reader["dek_wrapped"];
            var set = _vault.Decrypt(access, refresh, dek);
            set.AccessExpiresAt = reader["access_expires_at"] == DBNull.Value ? null : Convert.ToDateTime(reader["access_expires_at"]);
            set.RefreshExpiresAt = reader["refresh_expires_at"] == DBNull.Value ? null : Convert.ToDateTime(reader["refresh_expires_at"]);
            return set;
        }

        private string ResolveRedirectUri(string? requested)
        {
            if (!string.IsNullOrWhiteSpace(requested)) return requested!;
            if (!string.IsNullOrWhiteSpace(_settings.salespilot?.oauth_redirect_uri))
                return _settings.salespilot.oauth_redirect_uri;
            var baseUrl = string.IsNullOrWhiteSpace(_settings.baseUrl) ? "http://localhost:5051" : _settings.baseUrl.TrimEnd('/');
            return $"{baseUrl}/api/social/oauth/callback";
        }

        private bool SandboxForced() => _settings.salespilot?.sandbox_mode == true;

        private static SocialAccountDto ReadAccount(DbDataReader reader)
        {
            DateTime? accessExp = reader["access_expires_at"] == DBNull.Value ? null : Convert.ToDateTime(reader["access_expires_at"]);
            var status = reader["status"]?.ToString() ?? "";
            var warning = accessExp.HasValue && accessExp.Value <= DateTime.UtcNow.AddDays(7);
            var health = status == SocialAccountStatuses.NeedsReconnect ? "needs_reconnect"
                : status == SocialAccountStatuses.Disabled ? "disabled"
                : warning ? "expiry_warning" : "ok";
            return new SocialAccountDto
            {
                id = (Guid)reader["id"],
                organisation_id = Convert.ToInt64(reader["organisation_id"]),
                network = reader["network"]?.ToString() ?? "",
                external_id = reader["external_id"]?.ToString() ?? "",
                display_name = reader["display_name"]?.ToString() ?? "",
                handle = reader["handle"]?.ToString() ?? "",
                avatar_url = reader["avatar_url"]?.ToString() ?? "",
                status = status,
                connected_by_user_id = reader["connected_by_user_id"] == DBNull.Value ? null : Convert.ToInt64(reader["connected_by_user_id"]),
                last_synced_at = reader["last_synced_at"] == DBNull.Value ? null : Convert.ToDateTime(reader["last_synced_at"]),
                created_at = Convert.ToDateTime(reader["created_at"]),
                updated_at = Convert.ToDateTime(reader["updated_at"]),
                access_expires_at = accessExp,
                refresh_expires_at = reader["refresh_expires_at"] == DBNull.Value ? null : Convert.ToDateTime(reader["refresh_expires_at"]),
                expiry_warning = warning,
                health = health,
            };
        }
    }
}
