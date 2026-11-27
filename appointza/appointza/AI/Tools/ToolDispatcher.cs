using System.Text.Json;
using appointza.AI.Abstractions;
using appointza.AI.Context;
using appointza.AI.Models;
using appointza.Utils;
using Microsoft.Extensions.Caching.Memory;

namespace appointza.AI.Tools
{
    public sealed class ToolDispatcher : IToolDispatcher
    {
        private readonly IReadOnlyDictionary<string, IAssistantTool> _tools;
        private readonly IDbProvider _dbProvider;
        private readonly IMemoryCache _cache;
        private readonly ConversationContextService _conversations;

        public ToolDispatcher(
            IEnumerable<IAssistantTool> tools,
            IDbProvider dbProvider,
            IMemoryCache cache,
            ConversationContextService conversations)
        {
            _tools = tools.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);
            _dbProvider = dbProvider;
            _cache = cache;
            _conversations = conversations;
        }

        public IReadOnlyList<IAssistantTool> GetTools() => _tools.Values.ToList();

        public async Task<object?> ExecuteAsync(
            string toolName,
            string? argumentsJson,
            AssistantUserContext context,
            bool confirmed = false,
            CancellationToken cancellationToken = default)
        {
            if (!_tools.TryGetValue(toolName, out var tool))
                throw new InvalidOperationException($"Tool '{toolName}' is not allowed.");

            var argsJson = string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson;

            if (tool.RequiresConfirmation && !confirmed)
            {
                var token = Guid.NewGuid().ToString("N");
                var pending = new PendingAssistantAction
                {
                    Token = token,
                    ActionId = tool.Name,
                    ArgumentsJson = argsJson,
                    UserId = context.UserId,
                    OrganisationId = context.OrganisationId,
                    ConversationId = context.ConversationId,
                    Summary = BuildPendingSummary(tool.Name, argsJson),
                    ExpiresAtUtc = DateTime.UtcNow.AddMinutes(30)
                };
                _cache.Set(CacheKey(token), pending, TimeSpan.FromMinutes(30));
                await _conversations.SavePendingActionAsync(pending, cancellationToken);

                return new AssistantToolResult
                {
                    success = true,
                    requiresConfirmation = true,
                    confirmToken = token,
                    actionId = tool.Name,
                    summary = pending.Summary,
                    message = $"Please confirm: {pending.Summary}"
                };
            }

            using var doc = JsonDocument.Parse(argsJson);
            var result = await tool.ExecuteAsync(doc.RootElement.Clone(), context, cancellationToken);
            await WriteAuditAsync(toolName, argsJson, context, "executed");
            return result;
        }

        public async Task<object?> ConfirmAsync(
            string confirmToken,
            AssistantUserContext context,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(confirmToken))
                throw new ArgumentException("Confirmation token is required.");

            PendingAssistantAction? pending = null;
            if (_cache.TryGetValue(CacheKey(confirmToken), out PendingAssistantAction? cached))
                pending = cached;

            if (pending == null)
            {
                pending = await _conversations.TakePendingActionAsync(
                    confirmToken,
                    context.OrganisationId,
                    context.UserId,
                    cancellationToken);
            }
            else
            {
                _cache.Remove(CacheKey(confirmToken));
                // Also clear DB copy if present.
                _ = await _conversations.TakePendingActionAsync(
                    confirmToken,
                    context.OrganisationId,
                    context.UserId,
                    cancellationToken);
            }

            if (pending == null)
                throw new InvalidOperationException(
                    "This confirmation expired or was already used. Please ask again, then tap Confirm.");

            if (pending.UserId != context.UserId || pending.OrganisationId != context.OrganisationId)
                throw new UnauthorizedAccessException("Confirmation does not belong to this user.");

            if (pending.ExpiresAtUtc < DateTime.UtcNow)
                throw new InvalidOperationException(
                    "This confirmation expired. Please ask again, then tap Confirm.");

            return await ExecuteAsync(
                pending.ActionId,
                pending.ArgumentsJson,
                context,
                confirmed: true,
                cancellationToken);
        }

        private static string CacheKey(string token) => $"assistant:pending:{token}";

        private static string BuildPendingSummary(string actionId, string argsJson)
        {
            try
            {
                using var doc = JsonDocument.Parse(argsJson);
                var root = doc.RootElement;
                return actionId switch
                {
                    "create_room" =>
                        $"Create room {GetString(root, "roomNumber")}" +
                        (string.IsNullOrWhiteSpace(GetString(root, "roomName")) ? "" : $" ({GetString(root, "roomName")})") +
                        (string.IsNullOrWhiteSpace(GetString(root, "roomType")) ? "" : $", type {GetString(root, "roomType")}"),
                    "create_service" =>
                        $"Create service \"{GetString(root, "name")}\"" +
                        (GetLong(root, "price") > 0 ? $", price ₹{GetLong(root, "price")}" : "") +
                        (GetLong(root, "durationMinutes") > 0 ? $", {GetLong(root, "durationMinutes")} min" : ""),
                    "create_event" =>
                        $"Create event \"{GetString(root, "name")}\"" +
                        (string.IsNullOrWhiteSpace(GetString(root, "date")) ? "" : $" on {GetString(root, "date")}"),
                    _ => $"Run {actionId}"
                };
            }
            catch
            {
                return $"Run {actionId}";
            }
        }

        private static string GetString(JsonElement root, string name) =>
            root.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String
                ? p.GetString() ?? ""
                : "";

        private static long GetLong(JsonElement root, string name)
        {
            if (!root.TryGetProperty(name, out var p)) return 0;
            if (p.ValueKind == JsonValueKind.Number && p.TryGetInt64(out var n)) return n;
            if (p.ValueKind == JsonValueKind.String && long.TryParse(p.GetString(), out var s)) return s;
            return 0;
        }

        private async Task WriteAuditAsync(
            string actionId,
            string? argumentsJson,
            AssistantUserContext context,
            string result)
        {
            try
            {
                using var db = await _dbProvider.GetDb();
                await db.Connect();
                var cmd = db.GetCommand(@"
                    INSERT INTO ai_assistant_audit_logs
                        (organisation_id, user_id, conversation_id, action_id, action_arguments, result)
                    VALUES
                        (@organisation_id, @user_id, @conversation_id, @action_id, @action_arguments::jsonb, @result)");
                db.AddParameter(cmd, "organisation_id", DbTypes.Types.Long).Value = context.OrganisationId;
                db.AddParameter(cmd, "user_id", DbTypes.Types.Long).Value = context.UserId;
                var conv = db.AddParameter(cmd, "conversation_id", DbTypes.Types.Uuid);
                conv.Value = context.ConversationId.HasValue
                    ? context.ConversationId.Value
                    : DBNull.Value;
                db.AddParameter(cmd, "action_id", DbTypes.Types.String).Value = actionId;
                db.AddParameter(cmd, "action_arguments", DbTypes.Types.Json).Value =
                    string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson;
                db.AddParameter(cmd, "result", DbTypes.Types.String).Value = result;
                await db.ExecuteNonQuery(cmd);
            }
            catch
            {
                // Audit must not break assistant responses.
            }
        }
    }
}
