using System.Data.Common;
using System.Text.Json;
using appointza.Models;
using appointza.Utils;

namespace appointza.Services
{
    public class SocialPostService
    {
        private readonly IDbProvider _dbProvider;
        private readonly RequestState _requestState;
        private readonly SocialAccountService _accounts;
        private readonly FilesService _files;
        private readonly IMediaStorageProvider _mediaStorage;
        private readonly ILogger<SocialPostService> _logger;

        public SocialPostService(
            IDbProvider dbProvider,
            RequestState requestState,
            SocialAccountService accounts,
            FilesService files,
            IMediaStorageProvider mediaStorage,
            ILogger<SocialPostService> logger)
        {
            _dbProvider = dbProvider;
            _requestState = requestState;
            _accounts = accounts;
            _files = files;
            _mediaStorage = mediaStorage;
            _logger = logger;
        }

        public async Task<List<SocialPostDto>> ListAsync(string? status = null)
        {
            SocialAccess.Require(_requestState.usercontext, SocialAction.View);
            using var db = await _accounts.OpenAsync();
            var orgId = await _accounts.ResolveOrgIdAsync(db);
            return await LoadPostsAsync(db, orgId, status, null, null, null);
        }

        public async Task<SocialPostDto> GetAsync(Guid id)
        {
            SocialAccess.Require(_requestState.usercontext, SocialAction.View);
            using var db = await _accounts.OpenAsync();
            var orgId = await _accounts.ResolveOrgIdAsync(db);
            var post = (await LoadPostsAsync(db, orgId, null, null, null, id)).FirstOrDefault()
                       ?? throw new Exception("Post not found.");
            return post;
        }

        public async Task<List<SocialPostDto>> CalendarAsync(SocialCalendarQuery query)
        {
            SocialAccess.Require(_requestState.usercontext, SocialAction.View);
            using var db = await _accounts.OpenAsync();
            var orgId = await _accounts.ResolveOrgIdAsync(db);
            var from = query.from_utc == default ? DateTime.UtcNow.Date.AddDays(-7) : DateTime.SpecifyKind(query.from_utc, DateTimeKind.Utc);
            var to = query.to_utc == default ? DateTime.UtcNow.Date.AddDays(38) : DateTime.SpecifyKind(query.to_utc, DateTimeKind.Utc);
            return await LoadPostsAsync(db, orgId, query.status, query.network, (from, to), null);
        }

        public async Task<SocialPostDto> CreateAsync(SocialPostUpsertReq req)
        {
            SocialAccess.Require(_requestState.usercontext, req.publish_now ? SocialAction.Publish : SocialAction.Compose);
            using var db = await _accounts.OpenAsync();
            var orgId = await _accounts.ResolveOrgIdAsync(db);
            await ValidateUpsertAsync(db, orgId, req);

            var id = Guid.NewGuid();
            var status = ResolveWriteStatus(req);
            using (var cmd = db.GetCommand(@"
                INSERT INTO social_posts (id, organisation_id, author_user_id, body, status, scheduled_at, scheduled_tz, campaign_tags, created_at, updated_at)
                VALUES (@id, @org, @user, @body, @status, @sched, @tz,
                        ARRAY(SELECT jsonb_array_elements_text(@tags::jsonb)), @now, @now);"))
            {
                db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = id;
                db.AddParameter(cmd, "org", DbTypes.Types.Long).Value = orgId;
                db.AddParameter(cmd, "user", DbTypes.Types.Long).Value = _requestState.usercontext.userid;
                db.AddParameter(cmd, "body", DbTypes.Types.String).Value = req.body ?? "";
                db.AddParameter(cmd, "status", DbTypes.Types.String).Value = status;
                db.AddParameter(cmd, "sched", DbTypes.Types.DateTime).Value = (object?)ToUtc(req.scheduled_at) ?? DBNull.Value;
                db.AddParameter(cmd, "tz", DbTypes.Types.String).Value = string.IsNullOrWhiteSpace(req.scheduled_tz) ? "Asia/Kolkata" : req.scheduled_tz;
                db.AddParameter(cmd, "tags", DbTypes.Types.Json).Value = JsonSerializer.Serialize(req.campaign_tags ?? Array.Empty<string>());
                db.AddParameter(cmd, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                await db.ExecuteNonQuery(cmd);
            }

            await ReplaceTargetsAndMediaAsync(db, orgId, id, req, status);
            return (await LoadPostsAsync(db, orgId, null, null, null, id)).First();
        }

        public async Task<SocialPostDto> UpdateAsync(Guid id, SocialPostUpsertReq req)
        {
            SocialAccess.Require(_requestState.usercontext, req.publish_now ? SocialAction.Publish : SocialAction.Compose);
            using var db = await _accounts.OpenAsync();
            var orgId = await _accounts.ResolveOrgIdAsync(db);
            var existing = (await LoadPostsAsync(db, orgId, null, null, null, id)).FirstOrDefault()
                           ?? throw new Exception("Post not found.");
            if (existing.status is SocialPostStatuses.Published or SocialPostStatuses.Publishing)
                throw new Exception("Published or publishing posts cannot be edited.");
            await ValidateUpsertAsync(db, orgId, req);
            var status = ResolveWriteStatus(req);
            using (var cmd = db.GetCommand(@"
                UPDATE social_posts
                SET body = @body, status = @status, scheduled_at = @sched, scheduled_tz = @tz,
                    campaign_tags = ARRAY(SELECT jsonb_array_elements_text(@tags::jsonb)),
                    updated_at = @now
                WHERE id = @id AND organisation_id = @org;"))
            {
                db.AddParameter(cmd, "body", DbTypes.Types.String).Value = req.body ?? "";
                db.AddParameter(cmd, "status", DbTypes.Types.String).Value = status;
                db.AddParameter(cmd, "sched", DbTypes.Types.DateTime).Value = (object?)ToUtc(req.scheduled_at) ?? DBNull.Value;
                db.AddParameter(cmd, "tz", DbTypes.Types.String).Value = string.IsNullOrWhiteSpace(req.scheduled_tz) ? "Asia/Kolkata" : req.scheduled_tz;
                db.AddParameter(cmd, "tags", DbTypes.Types.Json).Value = JsonSerializer.Serialize(req.campaign_tags ?? Array.Empty<string>());
                db.AddParameter(cmd, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = id;
                db.AddParameter(cmd, "org", DbTypes.Types.Long).Value = orgId;
                await db.ExecuteNonQuery(cmd);
            }
            await ReplaceTargetsAndMediaAsync(db, orgId, id, req, status);
            return (await LoadPostsAsync(db, orgId, null, null, null, id)).First();
        }

        public async Task DeleteAsync(Guid id)
        {
            SocialAccess.Require(_requestState.usercontext, SocialAction.Compose);
            using var db = await _accounts.OpenAsync();
            var orgId = await _accounts.ResolveOrgIdAsync(db);
            var existing = (await LoadPostsAsync(db, orgId, null, null, null, id)).FirstOrDefault()
                           ?? throw new Exception("Post not found.");
            if (existing.status is SocialPostStatuses.Publishing)
                throw new Exception("Cannot delete a post while it is publishing.");
            using var cmd = db.GetCommand("DELETE FROM social_posts WHERE id = @id AND organisation_id = @org;");
            db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = id;
            db.AddParameter(cmd, "org", DbTypes.Types.Long).Value = orgId;
            await db.ExecuteNonQuery(cmd);
        }

        public async Task<SocialPostDto> RescheduleAsync(Guid id, SocialRescheduleReq req)
        {
            SocialAccess.Require(_requestState.usercontext, SocialAction.Compose);
            using var db = await _accounts.OpenAsync();
            var orgId = await _accounts.ResolveOrgIdAsync(db);
            var when = ToUtc(req.scheduled_at) ?? throw new Exception("scheduled_at is required.");
            using (var cmd = db.GetCommand(@"
                UPDATE social_posts
                SET scheduled_at = @sched, scheduled_tz = COALESCE(@tz, scheduled_tz),
                    status = CASE WHEN status IN ('draft','failed','cancelled') THEN 'scheduled' ELSE status END,
                    updated_at = @now
                WHERE id = @id AND organisation_id = @org
                  AND status IN ('draft','scheduled','failed','cancelled','partially_published');"))
            {
                db.AddParameter(cmd, "sched", DbTypes.Types.DateTime).Value = when;
                db.AddParameter(cmd, "tz", DbTypes.Types.String).Value = string.IsNullOrWhiteSpace(req.scheduled_tz) ? "Asia/Kolkata" : req.scheduled_tz!;
                db.AddParameter(cmd, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = id;
                db.AddParameter(cmd, "org", DbTypes.Types.Long).Value = orgId;
                var n = await db.ExecuteNonQuery(cmd);
                if (n <= 0) throw new Exception("Post cannot be rescheduled.");
            }
            using (var t = db.GetCommand(@"
                UPDATE social_post_targets
                SET status = 'scheduled', next_attempt_at = @sched
                WHERE post_id = @id AND status IN ('scheduled','queued','retrying','failed');"))
            {
                db.AddParameter(t, "sched", DbTypes.Types.DateTime).Value = when;
                db.AddParameter(t, "id", DbTypes.Types.Uuid).Value = id;
                await db.ExecuteNonQuery(t);
            }
            return (await LoadPostsAsync(db, orgId, null, null, null, id)).First();
        }

        public async Task<SocialPostDto> RetryFailedAsync(Guid id)
        {
            SocialAccess.Require(_requestState.usercontext, SocialAction.Publish);
            using var db = await _accounts.OpenAsync();
            var orgId = await _accounts.ResolveOrgIdAsync(db);
            var post = (await LoadPostsAsync(db, orgId, null, null, null, id)).FirstOrDefault()
                       ?? throw new Exception("Post not found.");

            using (var cmd = db.GetCommand(@"
                UPDATE social_post_targets t
                SET status = 'queued', next_attempt_at = @now, last_error_code = NULL, last_error_message = NULL
                FROM social_posts p
                WHERE t.post_id = p.id AND p.id = @id AND p.organisation_id = @org
                  AND t.status = 'failed'
                  AND COALESCE(t.external_post_id, '') = '';"))
            {
                db.AddParameter(cmd, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = id;
                db.AddParameter(cmd, "org", DbTypes.Types.Long).Value = orgId;
                await db.ExecuteNonQuery(cmd);
            }
            using (var cmd = db.GetCommand(@"
                UPDATE social_posts SET status = 'publishing', updated_at = @now
                WHERE id = @id AND organisation_id = @org;"))
            {
                db.AddParameter(cmd, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = id;
                db.AddParameter(cmd, "org", DbTypes.Types.Long).Value = orgId;
                await db.ExecuteNonQuery(cmd);
            }
            return (await LoadPostsAsync(db, orgId, null, null, null, id)).First();
        }

        public async Task<List<SocialPublishAttemptDto>> AttemptsAsync(Guid postId)
        {
            SocialAccess.Require(_requestState.usercontext, SocialAction.View);
            using var db = await _accounts.OpenAsync();
            var orgId = await _accounts.ResolveOrgIdAsync(db);
            _ = (await LoadPostsAsync(db, orgId, null, null, null, postId)).FirstOrDefault()
                ?? throw new Exception("Post not found.");
            using var cmd = db.GetCommand(@"
                SELECT a.*
                FROM social_publish_attempts a
                JOIN social_post_targets t ON t.id = a.post_target_id
                WHERE t.post_id = @id
                ORDER BY a.started_at DESC, a.id DESC;");
            db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = postId;
            var list = new List<SocialPublishAttemptDto>();
            using var reader = await db.Execute(cmd);
            while (await reader.ReadAsync())
            {
                list.Add(new SocialPublishAttemptDto
                {
                    id = Convert.ToInt64(reader["id"]),
                    post_target_id = (Guid)reader["post_target_id"],
                    attempt_no = Convert.ToInt32(reader["attempt_no"]),
                    started_at = Convert.ToDateTime(reader["started_at"]),
                    finished_at = reader["finished_at"] == DBNull.Value ? null : Convert.ToDateTime(reader["finished_at"]),
                    http_status = reader["http_status"] == DBNull.Value ? null : Convert.ToInt32(reader["http_status"]),
                    error_class = reader["error_class"] == DBNull.Value ? null : reader["error_class"]?.ToString(),
                    response_excerpt = reader["response_excerpt"] == DBNull.Value ? null : reader["response_excerpt"]?.ToString(),
                });
            }
            return list;
        }

        public async Task<SocialMediaAssetDto> UploadMediaAsync(IFormFile file, string? altText)
        {
            SocialAccess.Require(_requestState.usercontext, SocialAction.Compose);
            if (file == null || file.Length <= 0)
                throw new Exception("A media file is required.");
            if (file.Length > 50 * 1024 * 1024)
                throw new Exception("Media files must be 50 MB or smaller.");

            var mime = (file.ContentType ?? "").ToLowerInvariant();
            var kind = mime switch
            {
                "image/jpeg" or "image/jpg" or "image/png" or "image/webp" => SocialMediaKinds.Image,
                "image/gif" => SocialMediaKinds.Gif,
                "video/mp4" or "video/quicktime" => SocialMediaKinds.Video,
                "application/pdf" => SocialMediaKinds.Document,
                _ => throw new Exception("Unsupported media type. Use JPEG, PNG, WEBP, GIF, MP4, or PDF."),
            };

            using var db = await _accounts.OpenAsync();
            var orgId = await _accounts.ResolveOrgIdAsync(db);
            var assetId = Guid.NewGuid();
            string storageKey;
            string publicUrl;
            if (_mediaStorage.IsObjectStorageEnabled)
            {
                await using var ms = new MemoryStream();
                await file.CopyToAsync(ms);
                var stored = await _mediaStorage.PutAsync($"social/{orgId}/{assetId:N}", ms.ToArray(), mime);
                storageKey = stored.StorageKey;
                publicUrl = string.IsNullOrWhiteSpace(stored.PublicUrl) ? stored.StorageKey : stored.PublicUrl;
            }
            else
            {
                var ids = await _files.Upload(new List<IFormFile> { file });
                if (ids.Count == 0) throw new Exception("Media upload failed.");
                storageKey = ids[0].ToString();
                publicUrl = $"/api/Files/Get?id={ids[0]}";
            }
            using var cmd = db.GetCommand(@"
                INSERT INTO social_media_assets (
                    id, organisation_id, kind, storage_key, public_url, mime_type, bytes, alt_text, variants, created_at)
                VALUES (@id, @org, @kind, @key, @url, @mime, @bytes, @alt, '[]'::jsonb, @now);");
            db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = assetId;
            db.AddParameter(cmd, "org", DbTypes.Types.Long).Value = orgId;
            db.AddParameter(cmd, "kind", DbTypes.Types.String).Value = kind;
            db.AddParameter(cmd, "key", DbTypes.Types.String).Value = storageKey;
            db.AddParameter(cmd, "url", DbTypes.Types.String).Value = publicUrl;
            db.AddParameter(cmd, "mime", DbTypes.Types.String).Value = mime;
            db.AddParameter(cmd, "bytes", DbTypes.Types.Long).Value = file.Length;
            db.AddParameter(cmd, "alt", DbTypes.Types.String).Value = altText ?? "";
            db.AddParameter(cmd, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            await db.ExecuteNonQuery(cmd);

            return new SocialMediaAssetDto
            {
                id = assetId,
                organisation_id = orgId,
                kind = kind,
                storage_key = storageKey,
                public_url = publicUrl,
                mime_type = mime,
                bytes = file.Length,
                alt_text = altText ?? "",
                created_at = DateTime.UtcNow,
            };
        }

        public async Task UpdateMediaAltAsync(Guid id, string altText)
        {
            SocialAccess.Require(_requestState.usercontext, SocialAction.Compose);
            using var db = await _accounts.OpenAsync();
            var orgId = await _accounts.ResolveOrgIdAsync(db);
            using var cmd = db.GetCommand("UPDATE social_media_assets SET alt_text = @alt WHERE id = @id AND organisation_id = @org;");
            db.AddParameter(cmd, "alt", DbTypes.Types.String).Value = altText ?? "";
            db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = id;
            db.AddParameter(cmd, "org", DbTypes.Types.Long).Value = orgId;
            await db.ExecuteNonQuery(cmd);
        }

        private async Task ValidateUpsertAsync(IDb db, long orgId, SocialPostUpsertReq req)
        {
            if (req.targets == null || req.targets.Count == 0)
                throw new Exception("Select at least one connected social account.");
            var accounts = new Dictionary<Guid, SocialAccountDto>();
            using (var cmd = db.GetCommand("SELECT id, network, status FROM social_accounts WHERE organisation_id = @org;"))
            {
                db.AddParameter(cmd, "org", DbTypes.Types.Long).Value = orgId;
                using var reader = await db.Execute(cmd);
                while (await reader.ReadAsync())
                {
                    accounts[(Guid)reader["id"]] = new SocialAccountDto
                    {
                        id = (Guid)reader["id"],
                        network = reader["network"]?.ToString() ?? "",
                        status = reader["status"]?.ToString() ?? "",
                    };
                }
            }

            var media = await LoadMediaByIdsAsync(db, orgId, req.media_asset_ids ?? new List<Guid>());
            foreach (var target in req.targets)
            {
                if (!accounts.TryGetValue(target.social_account_id, out var account))
                    throw new Exception("A selected social account does not belong to this organisation.");
                if (account.status is SocialAccountStatuses.Revoked or SocialAccountStatuses.Disabled)
                    throw new Exception("A selected social account is disconnected or disabled.");
                var caption = string.IsNullOrWhiteSpace(target.body_override) ? req.body : target.body_override;
                var issues = SocialCaptionRules.Validate(account.network, caption, media);
                if (issues.Count > 0 && req.status != SocialPostStatuses.Draft && !req.publish_now && req.status != SocialPostStatuses.Draft)
                {
                    // drafts may be incomplete; schedule/publish must pass
                }
                if (issues.Count > 0 && (req.publish_now || req.status == SocialPostStatuses.Scheduled))
                    throw new Exception(issues[0].message);
            }
        }

        private static string ResolveWriteStatus(SocialPostUpsertReq req)
        {
            if (req.publish_now) return SocialPostStatuses.Publishing;
            if (string.Equals(req.status, SocialPostStatuses.Scheduled, StringComparison.OrdinalIgnoreCase))
            {
                if (req.scheduled_at == null) throw new Exception("scheduled_at is required to schedule a post.");
                return SocialPostStatuses.Scheduled;
            }
            return SocialPostStatuses.Draft;
        }

        private async Task ReplaceTargetsAndMediaAsync(IDb db, long orgId, Guid postId, SocialPostUpsertReq req, string postStatus)
        {
            using (var del = db.GetCommand("DELETE FROM social_post_media WHERE post_id = @id;"))
            {
                db.AddParameter(del, "id", DbTypes.Types.Uuid).Value = postId;
                await db.ExecuteNonQuery(del);
            }
            using (var del = db.GetCommand("DELETE FROM social_post_targets WHERE post_id = @id AND status <> 'published';"))
            {
                db.AddParameter(del, "id", DbTypes.Types.Uuid).Value = postId;
                await db.ExecuteNonQuery(del);
            }

            var targetStatus = postStatus == SocialPostStatuses.Draft
                ? SocialTargetStatuses.Scheduled
                : postStatus == SocialPostStatuses.Publishing
                    ? SocialTargetStatuses.Queued
                    : SocialTargetStatuses.Scheduled;
            var next = postStatus == SocialPostStatuses.Publishing
                ? DateTime.UtcNow
                : ToUtc(req.scheduled_at);

            foreach (var target in req.targets)
            {
                var targetId = Guid.NewGuid();
                using var cmd = db.GetCommand(@"
                    INSERT INTO social_post_targets (
                        id, post_id, social_account_id, body_override, network_options, status,
                        idempotency_key, attempt_count, next_attempt_at)
                    VALUES (@id, @post, @account, @override, @opts::jsonb, @status, @ikey, 0, @next);");
                db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = targetId;
                db.AddParameter(cmd, "post", DbTypes.Types.Uuid).Value = postId;
                db.AddParameter(cmd, "account", DbTypes.Types.Uuid).Value = target.social_account_id;
                db.AddParameter(cmd, "override", DbTypes.Types.String).Value = (object?)target.body_override ?? DBNull.Value;
                db.AddParameter(cmd, "opts", DbTypes.Types.Json).Value = string.IsNullOrWhiteSpace(target.network_options_json) ? "{}" : target.network_options_json!;
                db.AddParameter(cmd, "status", DbTypes.Types.String).Value = targetStatus;
                db.AddParameter(cmd, "ikey", DbTypes.Types.String).Value = $"{postId:N}:{target.social_account_id:N}";
                db.AddParameter(cmd, "next", DbTypes.Types.DateTime).Value = (object?)next ?? DBNull.Value;
                await db.ExecuteNonQuery(cmd);
            }

            var pos = 0;
            foreach (var mediaId in req.media_asset_ids ?? new List<Guid>())
            {
                using var cmd = db.GetCommand(@"
                    INSERT INTO social_post_media (post_id, media_asset_id, position)
                    SELECT @post, id, @pos FROM social_media_assets
                    WHERE id = @media AND organisation_id = @org;");
                db.AddParameter(cmd, "post", DbTypes.Types.Uuid).Value = postId;
                db.AddParameter(cmd, "pos", DbTypes.Types.Integer).Value = pos++;
                db.AddParameter(cmd, "media", DbTypes.Types.Uuid).Value = mediaId;
                db.AddParameter(cmd, "org", DbTypes.Types.Long).Value = orgId;
                await db.ExecuteNonQuery(cmd);
            }
        }

        private async Task<List<SocialPostDto>> LoadPostsAsync(
            IDb db, long orgId, string? status, string? network, (DateTime from, DateTime to)? range, Guid? id)
        {
            var sql = @"
                SELECT * FROM social_posts
                WHERE organisation_id = @org";
            if (id.HasValue) sql += " AND id = @id";
            if (!string.IsNullOrWhiteSpace(status)) sql += " AND status = @status";
            if (range.HasValue) sql += " AND COALESCE(scheduled_at, created_at) >= @from AND COALESCE(scheduled_at, created_at) < @to";
            sql += " ORDER BY COALESCE(scheduled_at, created_at) ASC, created_at DESC;";

            using var cmd = db.GetCommand(sql);
            db.AddParameter(cmd, "org", DbTypes.Types.Long).Value = orgId;
            if (id.HasValue) db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = id.Value;
            if (!string.IsNullOrWhiteSpace(status)) db.AddParameter(cmd, "status", DbTypes.Types.String).Value = status!;
            if (range.HasValue)
            {
                db.AddParameter(cmd, "from", DbTypes.Types.DateTime).Value = range.Value.from;
                db.AddParameter(cmd, "to", DbTypes.Types.DateTime).Value = range.Value.to;
            }

            var posts = new List<SocialPostDto>();
            using (var reader = await db.Execute(cmd))
            {
                while (await reader.ReadAsync())
                    posts.Add(ReadPost(reader));
            }

            foreach (var post in posts)
            {
                post.targets = await LoadTargetsAsync(db, post.id, network);
                post.media = await LoadPostMediaAsync(db, post.id);
            }

            if (!string.IsNullOrWhiteSpace(network))
                posts = posts.Where(p => p.targets.Any(t => t.network == network)).ToList();
            return posts;
        }

        private async Task<List<SocialPostTargetDto>> LoadTargetsAsync(IDb db, Guid postId, string? network)
        {
            using var cmd = db.GetCommand(@"
                SELECT t.*, a.network, a.display_name
                FROM social_post_targets t
                JOIN social_accounts a ON a.id = t.social_account_id
                WHERE t.post_id = @id
                ORDER BY a.network;");
            db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = postId;
            var list = new List<SocialPostTargetDto>();
            using var reader = await db.Execute(cmd);
            while (await reader.ReadAsync())
            {
                var dto = new SocialPostTargetDto
                {
                    id = (Guid)reader["id"],
                    post_id = (Guid)reader["post_id"],
                    social_account_id = (Guid)reader["social_account_id"],
                    network = reader["network"]?.ToString() ?? "",
                    account_name = reader["display_name"]?.ToString() ?? "",
                    body_override = reader["body_override"] == DBNull.Value ? null : reader["body_override"]?.ToString(),
                    network_options_json = reader["network_options"]?.ToString() ?? "{}",
                    status = reader["status"]?.ToString() ?? "",
                    idempotency_key = reader["idempotency_key"]?.ToString() ?? "",
                    attempt_count = Convert.ToInt32(reader["attempt_count"]),
                    next_attempt_at = reader["next_attempt_at"] == DBNull.Value ? null : Convert.ToDateTime(reader["next_attempt_at"]),
                    external_post_id = reader["external_post_id"] == DBNull.Value ? null : reader["external_post_id"]?.ToString(),
                    permalink = reader["permalink"] == DBNull.Value ? null : reader["permalink"]?.ToString(),
                    last_error_code = reader["last_error_code"] == DBNull.Value ? null : reader["last_error_code"]?.ToString(),
                    last_error_message = reader["last_error_message"] == DBNull.Value ? null : reader["last_error_message"]?.ToString(),
                    published_at = reader["published_at"] == DBNull.Value ? null : Convert.ToDateTime(reader["published_at"]),
                };
                if (string.IsNullOrWhiteSpace(network) || dto.network == network)
                    list.Add(dto);
            }
            return list;
        }

        private async Task<List<SocialMediaAssetDto>> LoadPostMediaAsync(IDb db, Guid postId)
        {
            using var cmd = db.GetCommand(@"
                SELECT m.*
                FROM social_post_media pm
                JOIN social_media_assets m ON m.id = pm.media_asset_id
                WHERE pm.post_id = @id
                ORDER BY pm.position;");
            db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = postId;
            var list = new List<SocialMediaAssetDto>();
            using var reader = await db.Execute(cmd);
            while (await reader.ReadAsync())
                list.Add(ReadMedia(reader));
            return list;
        }

        private async Task<List<SocialMediaAssetDto>> LoadMediaByIdsAsync(IDb db, long orgId, List<Guid> ids)
        {
            var list = new List<SocialMediaAssetDto>();
            foreach (var id in ids)
            {
                using var cmd = db.GetCommand("SELECT * FROM social_media_assets WHERE id = @id AND organisation_id = @org;");
                db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = id;
                db.AddParameter(cmd, "org", DbTypes.Types.Long).Value = orgId;
                using var reader = await db.Execute(cmd);
                if (await reader.ReadAsync())
                    list.Add(ReadMedia(reader));
                else
                    throw new Exception("A media asset does not belong to this organisation.");
            }
            return list;
        }

        private static SocialPostDto ReadPost(DbDataReader reader) => new()
        {
            id = (Guid)reader["id"],
            organisation_id = Convert.ToInt64(reader["organisation_id"]),
            author_user_id = Convert.ToInt64(reader["author_user_id"]),
            body = reader["body"]?.ToString() ?? "",
            status = reader["status"]?.ToString() ?? "",
            scheduled_at = reader["scheduled_at"] == DBNull.Value ? null : Convert.ToDateTime(reader["scheduled_at"]),
            scheduled_tz = reader["scheduled_tz"]?.ToString() ?? "Asia/Kolkata",
            campaign_tags = ReadTextArray(reader["campaign_tags"]),
            created_at = Convert.ToDateTime(reader["created_at"]),
            updated_at = Convert.ToDateTime(reader["updated_at"]),
        };

        private static SocialMediaAssetDto ReadMedia(DbDataReader reader) => new()
        {
            id = (Guid)reader["id"],
            organisation_id = Convert.ToInt64(reader["organisation_id"]),
            kind = reader["kind"]?.ToString() ?? "",
            storage_key = reader["storage_key"]?.ToString() ?? "",
            public_url = reader["public_url"]?.ToString() ?? "",
            mime_type = reader["mime_type"]?.ToString() ?? "",
            bytes = Convert.ToInt64(reader["bytes"]),
            width = reader["width"] == DBNull.Value ? null : Convert.ToInt32(reader["width"]),
            height = reader["height"] == DBNull.Value ? null : Convert.ToInt32(reader["height"]),
            duration_ms = reader["duration_ms"] == DBNull.Value ? null : Convert.ToInt32(reader["duration_ms"]),
            alt_text = reader["alt_text"]?.ToString() ?? "",
            variants_json = reader["variants"]?.ToString() ?? "[]",
            created_at = Convert.ToDateTime(reader["created_at"]),
        };

        private static string[] ReadTextArray(object value)
        {
            if (value == null || value == DBNull.Value) return Array.Empty<string>();
            if (value is string[] arr) return arr;
            if (value is Array a) return a.Cast<object>().Select(x => x?.ToString() ?? "").ToArray();
            return Array.Empty<string>();
        }

        private static DateTime? ToUtc(DateTime? value)
        {
            if (value == null) return null;
            var dt = value.Value;
            if (dt.Kind == DateTimeKind.Unspecified) return DateTime.SpecifyKind(dt, DateTimeKind.Utc);
            return dt.ToUniversalTime();
        }
    }
}
