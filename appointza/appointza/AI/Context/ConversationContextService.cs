using appointza.AI.Models;
using appointza.Utils;
using System.Text.Json;

namespace appointza.AI.Context
{
    public sealed class ConversationContextService
    {
        private readonly IDbProvider _dbProvider;

        public ConversationContextService(IDbProvider dbProvider)
        {
            _dbProvider = dbProvider;
        }

        public async Task<Guid> EnsureConversationAsync(
            Guid? conversationId,
            long organisationId,
            long userId,
            string? title,
            CancellationToken cancellationToken = default)
        {
            using var db = await _dbProvider.GetDb();
            await db.Connect();

            if (conversationId.HasValue && conversationId.Value != Guid.Empty)
            {
                var check = db.GetCommand(@"
                    SELECT id FROM ai_assistant_conversations
                    WHERE id = @id AND organisation_id = @organisation_id AND user_id = @user_id");
                db.AddParameter(check, "id", DbTypes.Types.Uuid).Value = conversationId.Value;
                db.AddParameter(check, "organisation_id", DbTypes.Types.Long).Value = organisationId;
                db.AddParameter(check, "user_id", DbTypes.Types.Long).Value = userId;
                using var reader = await db.Execute(check);
                if (await reader.ReadAsync(cancellationToken))
                    return conversationId.Value;

                throw new UnauthorizedAccessException("Conversation not found.");
            }

            var id = Guid.NewGuid();
            var insert = db.GetCommand(@"
                INSERT INTO ai_assistant_conversations
                    (id, organisation_id, user_id, title, status, context)
                VALUES
                    (@id, @organisation_id, @user_id, @title, 'active', '{}'::jsonb)");
            db.AddParameter(insert, "id", DbTypes.Types.Uuid).Value = id;
            db.AddParameter(insert, "organisation_id", DbTypes.Types.Long).Value = organisationId;
            db.AddParameter(insert, "user_id", DbTypes.Types.Long).Value = userId;
            db.AddParameter(insert, "title", DbTypes.Types.String).Value =
                string.IsNullOrWhiteSpace(title)
                    ? "New conversation"
                    : title.Trim().Length > 240 ? title.Trim()[..240] : title.Trim();
            await db.ExecuteNonQuery(insert);
            return id;
        }

        public async Task AddMessageAsync(
            Guid conversationId,
            string role,
            string content,
            object? metadata = null,
            CancellationToken cancellationToken = default)
        {
            using var db = await _dbProvider.GetDb();
            await db.Connect();
            var insert = db.GetCommand(@"
                INSERT INTO ai_assistant_messages (conversation_id, role, content, metadata)
                VALUES (@conversation_id, @role, @content, @metadata::jsonb)");
            db.AddParameter(insert, "conversation_id", DbTypes.Types.Uuid).Value = conversationId;
            db.AddParameter(insert, "role", DbTypes.Types.String).Value = role;
            db.AddParameter(insert, "content", DbTypes.Types.String).Value = content ?? "";
            db.AddParameter(insert, "metadata", DbTypes.Types.Json).Value =
                metadata == null ? "{}" : JsonSerializer.Serialize(metadata);
            await db.ExecuteNonQuery(insert);

            var touch = db.GetCommand(@"
                UPDATE ai_assistant_conversations
                SET updated_at = NOW()
                WHERE id = @conversation_id");
            db.AddParameter(touch, "conversation_id", DbTypes.Types.Uuid).Value = conversationId;
            await db.ExecuteNonQuery(touch);
        }

        public async Task<List<AIMessage>> GetHistoryAsync(
            Guid conversationId,
            int limit = 20,
            CancellationToken cancellationToken = default)
        {
            var result = new List<AIMessage>();
            using var db = await _dbProvider.GetDb();
            await db.Connect();
            var cmd = db.GetCommand(@"
                SELECT role, content
                FROM ai_assistant_messages
                WHERE conversation_id = @conversation_id
                ORDER BY id DESC
                LIMIT @limit");
            db.AddParameter(cmd, "conversation_id", DbTypes.Types.Uuid).Value = conversationId;
            db.AddParameter(cmd, "limit", DbTypes.Types.Integer).Value = limit;
            using var reader = await db.Execute(cmd);
            while (await reader.ReadAsync(cancellationToken))
            {
                result.Add(new AIMessage
                {
                    Role = reader["role"]?.ToString() ?? "",
                    Content = reader["content"]?.ToString() ?? ""
                });
            }

            result.Reverse();
            return result;
        }

        public async Task<List<AssistantConversationSummary>> ListAsync(
            long organisationId,
            long userId,
            CancellationToken cancellationToken = default)
        {
            var result = new List<AssistantConversationSummary>();
            using var db = await _dbProvider.GetDb();
            await db.Connect();
            var cmd = db.GetCommand(@"
                SELECT id, title, status, updated_at
                FROM ai_assistant_conversations
                WHERE organisation_id = @organisation_id AND user_id = @user_id
                ORDER BY updated_at DESC
                LIMIT 50");
            db.AddParameter(cmd, "organisation_id", DbTypes.Types.Long).Value = organisationId;
            db.AddParameter(cmd, "user_id", DbTypes.Types.Long).Value = userId;
            using var reader = await db.Execute(cmd);
            while (await reader.ReadAsync(cancellationToken))
            {
                result.Add(new AssistantConversationSummary
                {
                    id = reader["id"]?.ToString() ?? "",
                    title = reader["title"] == DBNull.Value ? null : reader["title"]?.ToString(),
                    status = reader["status"]?.ToString() ?? "active",
                    updatedAt = reader["updated_at"] == DBNull.Value
                        ? DateTime.UtcNow
                        : Convert.ToDateTime(reader["updated_at"])
                });
            }
            return result;
        }

        public async Task<AssistantConversationDetail?> GetAsync(
            Guid conversationId,
            long organisationId,
            long userId,
            CancellationToken cancellationToken = default)
        {
            using var db = await _dbProvider.GetDb();
            await db.Connect();

            var head = db.GetCommand(@"
                SELECT id, title FROM ai_assistant_conversations
                WHERE id = @id AND organisation_id = @organisation_id AND user_id = @user_id");
            db.AddParameter(head, "id", DbTypes.Types.Uuid).Value = conversationId;
            db.AddParameter(head, "organisation_id", DbTypes.Types.Long).Value = organisationId;
            db.AddParameter(head, "user_id", DbTypes.Types.Long).Value = userId;

            string? title = null;
            using (var reader = await db.Execute(head))
            {
                if (!await reader.ReadAsync(cancellationToken))
                    return null;
                title = reader["title"] == DBNull.Value ? null : reader["title"]?.ToString();
            }

            var detail = new AssistantConversationDetail
            {
                id = conversationId.ToString(),
                title = title
            };

            var msg = db.GetCommand(@"
                SELECT id, role, content, created_at
                FROM ai_assistant_messages
                WHERE conversation_id = @id
                ORDER BY id ASC");
            db.AddParameter(msg, "id", DbTypes.Types.Uuid).Value = conversationId;
            using var msgReader = await db.Execute(msg);
            while (await msgReader.ReadAsync(cancellationToken))
            {
                detail.messages.Add(new AssistantMessageDto
                {
                    id = msgReader["id"] == DBNull.Value ? 0 : Convert.ToInt64(msgReader["id"]),
                    role = msgReader["role"]?.ToString() ?? "",
                    content = msgReader["content"]?.ToString() ?? "",
                    createdAt = msgReader["created_at"] == DBNull.Value
                        ? DateTime.UtcNow
                        : Convert.ToDateTime(msgReader["created_at"])
                });
            }

            return detail;
        }

        public async Task DeleteAsync(
            Guid conversationId,
            long organisationId,
            long userId,
            CancellationToken cancellationToken = default)
        {
            using var db = await _dbProvider.GetDb();
            await db.Connect();
            var cmd = db.GetCommand(@"
                DELETE FROM ai_assistant_conversations
                WHERE id = @id AND organisation_id = @organisation_id AND user_id = @user_id");
            db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = conversationId;
            db.AddParameter(cmd, "organisation_id", DbTypes.Types.Long).Value = organisationId;
            db.AddParameter(cmd, "user_id", DbTypes.Types.Long).Value = userId;
            await db.ExecuteNonQuery(cmd);
        }

        public async Task SaveFeedbackAsync(
            AssistantFeedbackRequest req,
            long userId,
            CancellationToken cancellationToken = default)
        {
            if (!Guid.TryParse(req.conversationId, out var convId))
                throw new ArgumentException("Invalid conversation id.");

            using var db = await _dbProvider.GetDb();
            await db.Connect();
            var cmd = db.GetCommand(@"
                INSERT INTO ai_assistant_feedback
                    (conversation_id, message_id, user_id, rating, comments)
                VALUES
                    (@conversation_id, @message_id, @user_id, @rating, @comments)");
            db.AddParameter(cmd, "conversation_id", DbTypes.Types.Uuid).Value = convId;
            var mid = db.AddParameter(cmd, "message_id", DbTypes.Types.Long);
            mid.Value = req.messageId.HasValue ? req.messageId.Value : DBNull.Value;
            db.AddParameter(cmd, "user_id", DbTypes.Types.Long).Value = userId;
            db.AddParameter(cmd, "rating", DbTypes.Types.Integer).Value = req.rating;
            db.AddParameter(cmd, "comments", DbTypes.Types.String).Value = req.comments ?? "";
            await db.ExecuteNonQuery(cmd);
        }

        public async Task SavePendingActionAsync(
            PendingAssistantAction pending,
            CancellationToken cancellationToken = default)
        {
            if (pending.ConversationId == null || pending.ConversationId == Guid.Empty)
                return;

            var payload = JsonSerializer.Serialize(pending);
            using var db = await _dbProvider.GetDb();
            await db.Connect();
            var cmd = db.GetCommand(@"
                UPDATE ai_assistant_conversations
                SET context = jsonb_set(
                        COALESCE(context, '{}'::jsonb),
                        '{pendingAction}',
                        @pending::jsonb,
                        true),
                    updated_at = NOW()
                WHERE id = @id
                  AND organisation_id = @organisation_id
                  AND user_id = @user_id");
            db.AddParameter(cmd, "id", DbTypes.Types.Uuid).Value = pending.ConversationId.Value;
            db.AddParameter(cmd, "organisation_id", DbTypes.Types.Long).Value = pending.OrganisationId;
            db.AddParameter(cmd, "user_id", DbTypes.Types.Long).Value = pending.UserId;
            db.AddParameter(cmd, "pending", DbTypes.Types.Json).Value = payload;
            await db.ExecuteNonQuery(cmd);
        }

        public async Task<PendingAssistantAction?> TakePendingActionAsync(
            string confirmToken,
            long organisationId,
            long userId,
            CancellationToken cancellationToken = default)
        {
            using var db = await _dbProvider.GetDb();
            await db.Connect();

            var select = db.GetCommand(@"
                SELECT id, context
                FROM ai_assistant_conversations
                WHERE organisation_id = @organisation_id
                  AND user_id = @user_id
                  AND context ? 'pendingAction'
                ORDER BY updated_at DESC
                LIMIT 20");
            db.AddParameter(select, "organisation_id", DbTypes.Types.Long).Value = organisationId;
            db.AddParameter(select, "user_id", DbTypes.Types.Long).Value = userId;

            Guid? conversationId = null;
            PendingAssistantAction? pending = null;
            using (var reader = await db.Execute(select))
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    var contextJson = reader["context"] == DBNull.Value
                        ? "{}"
                        : reader["context"]?.ToString() ?? "{}";
                    try
                    {
                        using var doc = JsonDocument.Parse(contextJson);
                        if (!doc.RootElement.TryGetProperty("pendingAction", out var pendingEl))
                            continue;
                        var candidate = JsonSerializer.Deserialize<PendingAssistantAction>(pendingEl.GetRawText());
                        if (candidate == null) continue;
                        if (!string.Equals(candidate.Token, confirmToken, StringComparison.Ordinal))
                            continue;
                        if (candidate.ExpiresAtUtc < DateTime.UtcNow)
                            continue;
                        pending = candidate;
                        conversationId = reader["id"] == DBNull.Value
                            ? null
                            : (Guid)reader["id"];
                        break;
                    }
                    catch
                    {
                        // ignore bad context rows
                    }
                }
            }

            if (pending == null || conversationId == null)
                return null;

            var clear = db.GetCommand(@"
                UPDATE ai_assistant_conversations
                SET context = COALESCE(context, '{}'::jsonb) - 'pendingAction',
                    updated_at = NOW()
                WHERE id = @id");
            db.AddParameter(clear, "id", DbTypes.Types.Uuid).Value = conversationId.Value;
            await db.ExecuteNonQuery(clear);
            return pending;
        }
    }
}
