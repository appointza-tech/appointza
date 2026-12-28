using appointza.Models;
using appointza.Utils;
using Microsoft.Extensions.Options;

namespace appointza.Services
{
    public class SocialPublishService
    {
        private readonly IDbProvider _dbProvider;
        private readonly SocialTokenVault _vault;
        private readonly SocialAdapterRegistry _adapters;
        private readonly ApplicationEnvironmentSalespilot _options;
        private readonly ILogger<SocialPublishService> _logger;

        public SocialPublishService(
            IDbProvider dbProvider,
            SocialTokenVault vault,
            SocialAdapterRegistry adapters,
            IOptions<ApplicationEnvironment> settings,
            ILogger<SocialPublishService> logger)
        {
            _dbProvider = dbProvider;
            _vault = vault;
            _adapters = adapters;
            _options = settings.Value.salespilot ?? new ApplicationEnvironmentSalespilot();
            _logger = logger;
        }

        public async Task ProcessDueTargetsAsync(CancellationToken ct)
        {
            _vault.EnsureConfigured();
            using var db = await _dbProvider.GetDb();
            await db.Connect();
            await SocialSchemaBootstrap.EnsureAsync(db);

            var claimed = await ClaimDueTargetsAsync(db, Math.Max(1, _options.publish_batch_size));
            foreach (var targetId in claimed)
            {
                if (ct.IsCancellationRequested) break;
                try
                {
                    await PublishTargetAsync(db, targetId, ct);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Social publish failed for target {TargetId}", targetId);
                }
            }
        }

        public async Task RefreshExpiringTokensAsync(CancellationToken ct)
        {
            _vault.EnsureConfigured();
            using var db = await _dbProvider.GetDb();
            await db.Connect();
            await SocialSchemaBootstrap.EnsureAsync(db);

            using var cmd = db.GetCommand(@"
                SELECT t.social_account_id, t.access_token_enc, t.refresh_token_enc, t.dek_wrapped,
                       t.access_expires_at, t.refresh_expires_at, a.network, a.organisation_id, a.status
                FROM social_oauth_tokens t
                JOIN social_accounts a ON a.id = t.social_account_id
                WHERE a.status IN ('connected', 'needs_reconnect')
                  AND t.access_expires_at IS NOT NULL
                  AND t.access_expires_at <= @soon
                ORDER BY t.access_expires_at ASC
                LIMIT 25;");
            db.AddParameter(cmd, "soon", DbTypes.Types.DateTime).Value = DateTime.UtcNow.AddHours(Math.Max(1, _options.refresh_lookahead_hours));

            var rows = new List<(Guid accountId, byte[] access, byte[]? refresh, byte[] dek, DateTime? accessExp, string network)>();
            using (var reader = await db.Execute(cmd))
            {
                while (await reader.ReadAsync())
                {
                    rows.Add((
                        (Guid)reader["social_account_id"],
                        (byte[])reader["access_token_enc"],
                        reader["refresh_token_enc"] == DBNull.Value ? null : (byte[])reader["refresh_token_enc"],
                        (byte[])reader["dek_wrapped"],
                        reader["access_expires_at"] == DBNull.Value ? null : Convert.ToDateTime(reader["access_expires_at"]),
                        reader["network"]?.ToString() ?? ""
                    ));
                }
            }

            foreach (var row in rows)
            {
                if (ct.IsCancellationRequested) break;
                try
                {
                    var tokens = _vault.Decrypt(row.access, row.refresh, row.dek);
                    if (string.IsNullOrWhiteSpace(tokens.RefreshToken) || tokens.AccessToken.StartsWith("sandbox:", StringComparison.Ordinal))
                    {
                        if (row.accessExp.HasValue && row.accessExp.Value <= DateTime.UtcNow.AddHours(12))
                            await MarkNeedsReconnect(db, row.accountId, "Token cannot be refreshed and is near expiry.");
                        continue;
                    }

                    var refreshed = await _adapters.Get(row.network).RefreshAsync(tokens, ct);
                    var enc = _vault.Encrypt(refreshed.AccessToken, refreshed.RefreshToken);
                    using var upd = db.GetCommand(@"
                        UPDATE social_oauth_tokens
                        SET access_token_enc = @access, refresh_token_enc = @refresh, dek_wrapped = @dek,
                            access_expires_at = @aexp, rotated_at = @now, last_refresh_error = NULL, updated_at = @now
                        WHERE social_account_id = @id;");
                    db.AddParameter(upd, "access", DbTypes.Types.ByteArray).Value = enc.AccessTokenEnc;
                    db.AddParameter(upd, "refresh", DbTypes.Types.ByteArray).Value = (object?)enc.RefreshTokenEnc ?? DBNull.Value;
                    db.AddParameter(upd, "dek", DbTypes.Types.ByteArray).Value = enc.DekWrapped;
                    db.AddParameter(upd, "aexp", DbTypes.Types.DateTime).Value = (object?)refreshed.AccessExpiresAt ?? DateTime.UtcNow.AddDays(30);
                    db.AddParameter(upd, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                    db.AddParameter(upd, "id", DbTypes.Types.Uuid).Value = row.accountId;
                    await db.ExecuteNonQuery(upd);

                    using var ok = db.GetCommand("UPDATE social_accounts SET status = 'connected', last_synced_at = @now, updated_at = @now WHERE id = @id AND status <> 'disabled';");
                    db.AddParameter(ok, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                    db.AddParameter(ok, "id", DbTypes.Types.Uuid).Value = row.accountId;
                    await db.ExecuteNonQuery(ok);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Social token refresh failed for account {AccountId}", row.accountId);
                    await MarkNeedsReconnect(db, row.accountId, "Token refresh failed.");
                    using var err = db.GetCommand("UPDATE social_oauth_tokens SET last_refresh_error = @err, updated_at = @now WHERE social_account_id = @id;");
                    db.AddParameter(err, "err", DbTypes.Types.String).Value = "refresh_failed";
                    db.AddParameter(err, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                    db.AddParameter(err, "id", DbTypes.Types.Uuid).Value = row.accountId;
                    await db.ExecuteNonQuery(err);
                }
            }
        }

        private async Task<List<Guid>> ClaimDueTargetsAsync(IDb db, int batchSize)
        {
            using var cmd = db.GetCommand(@"
                WITH claimable AS (
                    SELECT t.id
                    FROM social_post_targets t
                    JOIN social_posts p ON p.id = t.post_id
                    WHERE t.status IN ('scheduled', 'queued', 'retrying')
                      AND COALESCE(t.next_attempt_at, p.scheduled_at, NOW()) <= NOW()
                      AND p.status IN ('scheduled', 'publishing', 'partially_published')
                    ORDER BY COALESCE(t.next_attempt_at, p.scheduled_at) ASC
                    FOR UPDATE OF t SKIP LOCKED
                    LIMIT @batch
                )
                UPDATE social_post_targets t
                SET status = 'publishing'
                FROM claimable c
                WHERE t.id = c.id
                RETURNING t.id;");
            db.AddParameter(cmd, "batch", DbTypes.Types.Integer).Value = batchSize;
            var ids = new List<Guid>();
            using var reader = await db.Execute(cmd);
            while (await reader.ReadAsync())
                ids.Add((Guid)reader["id"]);
            return ids;
        }

        private async Task PublishTargetAsync(IDb db, Guid targetId, CancellationToken ct)
        {
            using var load = db.GetCommand(@"
                SELECT t.*, p.body, p.organisation_id, p.id AS post_id, a.network, a.external_id, a.status AS account_status, a.id AS account_id
                FROM social_post_targets t
                JOIN social_posts p ON p.id = t.post_id
                JOIN social_accounts a ON a.id = t.social_account_id
                WHERE t.id = @id;");
            db.AddParameter(load, "id", DbTypes.Types.Uuid).Value = targetId;
            Guid postId;
            Guid accountId;
            string network, externalId, body, bodyOverride, options, existingExternal, containerId, accountStatus;
            int attemptCount;
            using (var reader = await db.Execute(load))
            {
                if (!await reader.ReadAsync()) return;
                postId = (Guid)reader["post_id"];
                accountId = (Guid)reader["account_id"];
                network = reader["network"]?.ToString() ?? "";
                externalId = reader["external_id"]?.ToString() ?? "";
                body = reader["body"]?.ToString() ?? "";
                bodyOverride = reader["body_override"] == DBNull.Value ? "" : reader["body_override"]?.ToString() ?? "";
                options = reader["network_options"]?.ToString() ?? "{}";
                existingExternal = reader["external_post_id"] == DBNull.Value ? "" : reader["external_post_id"]?.ToString() ?? "";
                containerId = reader["container_id"] == DBNull.Value ? "" : reader["container_id"]?.ToString() ?? "";
                accountStatus = reader["account_status"]?.ToString() ?? "";
                attemptCount = Convert.ToInt32(reader["attempt_count"]);
            }

            if (SocialPublishStateMachine.ShouldSkipNetworkCall(existingExternal, null))
            {
                await MarkTargetPublished(db, targetId, existingExternal, null);
                await RollupPostAsync(db, postId);
                return;
            }

            if (accountStatus is SocialAccountStatuses.NeedsReconnect or SocialAccountStatuses.Revoked or SocialAccountStatuses.Disabled)
            {
                await FailTargetAsync(db, targetId, postId, attemptCount + 1, SocialErrorClasses.Auth, "account", "Social account is not connected.", null, "account_status");
                return;
            }

            var tokens = await LoadTokensAsync(db, accountId);
            if (tokens == null)
            {
                await FailTargetAsync(db, targetId, postId, attemptCount + 1, SocialErrorClasses.Auth, "missing_token", "No stored token for this account.", null, "");
                await MarkNeedsReconnect(db, accountId, "missing_token");
                return;
            }

            var media = await LoadMediaAsync(db, postId);
            var started = DateTime.UtcNow;
            var attemptNo = attemptCount + 1;
            var result = await _adapters.Get(network).PublishAsync(new SocialPublishRequest
            {
                Network = network,
                AccessToken = tokens.AccessToken,
                ExternalAccountId = externalId,
                Caption = body,
                BodyOverride = string.IsNullOrWhiteSpace(bodyOverride) ? null : bodyOverride,
                NetworkOptionsJson = options,
                Media = media,
                ExistingExternalPostId = existingExternal,
                ContainerId = containerId,
                DryRun = _options.sandbox_mode,
            }, ct);

            await InsertAttemptAsync(db, targetId, attemptNo, started, result);

            if (result.success)
            {
                await MarkTargetPublished(db, targetId, result.external_post_id, result.permalink, result.container_id);
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(result.container_id))
                {
                    using var c = db.GetCommand("UPDATE social_post_targets SET container_id = @c WHERE id = @id;");
                    db.AddParameter(c, "c", DbTypes.Types.String).Value = result.container_id!;
                    db.AddParameter(c, "id", DbTypes.Types.Uuid).Value = targetId;
                    await db.ExecuteNonQuery(c);
                }

                if (result.error_class == SocialErrorClasses.Auth)
                    await MarkNeedsReconnect(db, accountId, result.error_code);

                if (SocialPublishStateMachine.IsRetryable(result.error_class) && attemptNo < Math.Max(1, _options.max_publish_attempts))
                {
                    var next = DateTime.UtcNow.Add(SocialPublishStateMachine.BackoffWithJitter(attemptNo));
                    using var retry = db.GetCommand(@"
                        UPDATE social_post_targets
                        SET status = 'retrying', attempt_count = @n, next_attempt_at = @next,
                            last_error_code = @code, last_error_message = @msg
                        WHERE id = @id;");
                    db.AddParameter(retry, "n", DbTypes.Types.Integer).Value = attemptNo;
                    db.AddParameter(retry, "next", DbTypes.Types.DateTime).Value = next;
                    db.AddParameter(retry, "code", DbTypes.Types.String).Value = result.error_code ?? "";
                    db.AddParameter(retry, "msg", DbTypes.Types.String).Value = result.error_message ?? "";
                    db.AddParameter(retry, "id", DbTypes.Types.Uuid).Value = targetId;
                    await db.ExecuteNonQuery(retry);
                }
                else
                {
                    await FailTargetAsync(db, targetId, postId, attemptNo, result.error_class, result.error_code, result.error_message, result.http_status, result.response_excerpt);
                    return;
                }
            }

            await RollupPostAsync(db, postId);
        }

        private async Task FailTargetAsync(IDb db, Guid targetId, Guid postId, int attemptNo, string errorClass, string? code, string? message, int? http, string? excerpt)
        {
            using var cmd = db.GetCommand(@"
                UPDATE social_post_targets
                SET status = 'failed', attempt_count = @n, last_error_code = @code, last_error_message = @msg
                WHERE id = @id;");
            db.AddParameter(cmd, "n", DbTypes.Types.Integer).Value = attemptNo;
            db.AddParameter(cmd, "code", DbTypes.Types.String).Value = code ?? errorClass;
            db.AddParameter(cmd, "msg", DbTypes.Types.String).Value = message ?? "";
            db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = targetId;
            await db.ExecuteNonQuery(cmd);
            await RollupPostAsync(db, postId);
        }

        private async Task MarkTargetPublished(IDb db, Guid targetId, string? externalId, string? permalink, string? containerId = null)
        {
            using var cmd = db.GetCommand(@"
                UPDATE social_post_targets
                SET status = 'published', external_post_id = COALESCE(@ext, external_post_id),
                    permalink = COALESCE(@link, permalink), container_id = COALESCE(@cid, container_id),
                    published_at = @now, last_error_code = NULL, last_error_message = NULL
                WHERE id = @id;");
            db.AddParameter(cmd, "ext", DbTypes.Types.String).Value = (object?)externalId ?? DBNull.Value;
            db.AddParameter(cmd, "link", DbTypes.Types.String).Value = (object?)permalink ?? DBNull.Value;
            db.AddParameter(cmd, "cid", DbTypes.Types.String).Value = (object?)containerId ?? DBNull.Value;
            db.AddParameter(cmd, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = targetId;
            await db.ExecuteNonQuery(cmd);
        }

        private async Task RollupPostAsync(IDb db, Guid postId)
        {
            using var cmd = db.GetCommand("SELECT status FROM social_post_targets WHERE post_id = @id;");
            db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = postId;
            var statuses = new List<string>();
            using (var reader = await db.Execute(cmd))
            {
                while (await reader.ReadAsync())
                    statuses.Add(reader["status"]?.ToString() ?? "");
            }
            var rollup = SocialPublishStateMachine.RollupPostStatus(statuses);
            using var upd = db.GetCommand("UPDATE social_posts SET status = @status, updated_at = @now WHERE id = @id;");
            db.AddParameter(upd, "status", DbTypes.Types.String).Value = rollup;
            db.AddParameter(upd, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            db.AddParameter(upd, "id", DbTypes.Types.Uuid).Value = postId;
            await db.ExecuteNonQuery(upd);
        }

        private async Task InsertAttemptAsync(IDb db, Guid targetId, int attemptNo, DateTime started, SocialPublishResult result)
        {
            using var cmd = db.GetCommand(@"
                INSERT INTO social_publish_attempts (post_target_id, attempt_no, started_at, finished_at, http_status, error_class, response_excerpt)
                VALUES (@tid, @n, @start, @end, @http, @cls, @excerpt);");
            db.AddParameter(cmd, "tid", DbTypes.Types.Uuid).Value = targetId;
            db.AddParameter(cmd, "n", DbTypes.Types.Integer).Value = attemptNo;
            db.AddParameter(cmd, "start", DbTypes.Types.DateTime).Value = started;
            db.AddParameter(cmd, "end", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            db.AddParameter(cmd, "http", DbTypes.Types.Integer).Value = (object?)result.http_status ?? DBNull.Value;
            db.AddParameter(cmd, "cls", DbTypes.Types.String).Value = result.success ? (object)DBNull.Value : result.error_class;
            db.AddParameter(cmd, "excerpt", DbTypes.Types.String).Value = result.response_excerpt ?? "";
            await db.ExecuteNonQuery(cmd);
        }

        private async Task<SocialTokenSet?> LoadTokensAsync(IDb db, Guid accountId)
        {
            using var cmd = db.GetCommand("SELECT access_token_enc, refresh_token_enc, dek_wrapped FROM social_oauth_tokens WHERE social_account_id = @id;");
            db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = accountId;
            using var reader = await db.Execute(cmd);
            if (!await reader.ReadAsync()) return null;
            return _vault.Decrypt(
                (byte[])reader["access_token_enc"],
                reader["refresh_token_enc"] == DBNull.Value ? null : (byte[])reader["refresh_token_enc"],
                (byte[])reader["dek_wrapped"]);
        }

        private async Task<List<SocialMediaAssetDto>> LoadMediaAsync(IDb db, Guid postId)
        {
            using var cmd = db.GetCommand(@"
                SELECT m.* FROM social_post_media pm
                JOIN social_media_assets m ON m.id = pm.media_asset_id
                WHERE pm.post_id = @id ORDER BY pm.position;");
            db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = postId;
            var list = new List<SocialMediaAssetDto>();
            using var reader = await db.Execute(cmd);
            while (await reader.ReadAsync())
            {
                list.Add(new SocialMediaAssetDto
                {
                    id = (Guid)reader["id"],
                    kind = reader["kind"]?.ToString() ?? "",
                    public_url = reader["public_url"]?.ToString() ?? "",
                    mime_type = reader["mime_type"]?.ToString() ?? "",
                    alt_text = reader["alt_text"]?.ToString() ?? "",
                });
            }
            return list;
        }

        private static async Task MarkNeedsReconnect(IDb db, Guid accountId, string reason)
        {
            using var cmd = db.GetCommand("UPDATE social_accounts SET status = 'needs_reconnect', updated_at = @now WHERE id = @id AND status <> 'revoked';");
            db.AddParameter(cmd, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = accountId;
            await db.ExecuteNonQuery(cmd);
        }
    }

    public class SocialPublishWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<SocialPublishWorker> _logger;
        private readonly int _pollMs;

        public SocialPublishWorker(IServiceScopeFactory scopeFactory, IOptions<ApplicationEnvironment> settings, ILogger<SocialPublishWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
            _pollMs = Math.Max(2000, settings.Value.salespilot?.publish_poll_interval_ms ?? 5000);
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("Salespilot publish worker started (poll={PollMs}ms)", _pollMs);
            using (var initialScope = _scopeFactory.CreateScope())
            {
                var vault = initialScope.ServiceProvider.GetRequiredService<SocialTokenVault>();
                if (!vault.IsConfigured)
                {
                    _logger.LogWarning("Salespilot publish worker paused because the social token master key is not configured.");
                    return;
                }
            }
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var publisher = scope.ServiceProvider.GetRequiredService<SocialPublishService>();
                    await publisher.ProcessDueTargetsAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    _logger.LogError(ex, "Salespilot publish worker loop error");
                }

                try { await Task.Delay(_pollMs, stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
        }
    }

    public class SocialTokenRefreshWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<SocialTokenRefreshWorker> _logger;
        private readonly int _pollMs;

        public SocialTokenRefreshWorker(IServiceScopeFactory scopeFactory, IOptions<ApplicationEnvironment> settings, ILogger<SocialTokenRefreshWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
            _pollMs = Math.Max(15000, settings.Value.salespilot?.refresh_poll_interval_ms ?? 60000);
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("Salespilot token refresh worker started (poll={PollMs}ms)", _pollMs);
            using (var initialScope = _scopeFactory.CreateScope())
            {
                var vault = initialScope.ServiceProvider.GetRequiredService<SocialTokenVault>();
                if (!vault.IsConfigured)
                {
                    _logger.LogWarning("Salespilot token refresh worker paused because the social token master key is not configured.");
                    return;
                }
            }
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var publisher = scope.ServiceProvider.GetRequiredService<SocialPublishService>();
                    await publisher.RefreshExpiringTokensAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    _logger.LogError(ex, "Salespilot token refresh worker loop error");
                }

                try { await Task.Delay(_pollMs, stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
        }
    }
}
