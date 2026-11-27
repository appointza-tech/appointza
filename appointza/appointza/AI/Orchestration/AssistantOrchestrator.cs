using System.Text.Json;
using appointza.AI.Abstractions;
using appointza.AI.Context;
using appointza.AI.Models;
using appointza.AI.Navigation;
using appointza.AI.Providers;
using Microsoft.Extensions.Options;

namespace appointza.AI.Orchestration
{
    public sealed class AssistantOrchestrator
    {
        private readonly IAIProvider _ai;
        private readonly IKnowledgeService _knowledge;
        private readonly IToolDispatcher _tools;
        private readonly ConversationContextService _conversations;
        private readonly AISettings _settings;

        public AssistantOrchestrator(
            IAIProvider ai,
            IKnowledgeService knowledge,
            IToolDispatcher tools,
            ConversationContextService conversations,
            IOptions<ApplicationEnvironmentAI> aiOptions)
        {
            _ai = ai;
            _knowledge = knowledge;
            _tools = tools;
            _conversations = conversations;
            _settings = aiOptions.Value.ToSettings();
        }

        public AssistantStatusResponse GetStatus()
        {
            return new AssistantStatusResponse
            {
                enabled = _settings.Enabled,
                aiConfigured = _ai.IsConfigured,
                assistantName = string.IsNullOrWhiteSpace(_settings.AssistantName)
                    ? "Appointza Assistant"
                    : _settings.AssistantName,
                provider = _settings.Provider
            };
        }

        public async Task<AssistantChatResponse> ConfirmAsync(
            AssistantConfirmRequest request,
            AssistantUserContext user,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(request.confirmToken))
                throw new ArgumentException("Confirmation token is required.");

            Guid? existingId = null;
            if (!string.IsNullOrWhiteSpace(request.conversationId) &&
                Guid.TryParse(request.conversationId, out var parsed))
            {
                existingId = parsed;
            }

            var conversationId = await _conversations.EnsureConversationAsync(
                existingId,
                user.OrganisationId,
                user.UserId,
                "Confirm action",
                cancellationToken);
            user.ConversationId = conversationId;

            await _conversations.AddMessageAsync(
                conversationId,
                "user",
                "Confirm",
                new { confirmToken = request.confirmToken },
                cancellationToken);

            var toolResult = await _tools.ConfirmAsync(request.confirmToken, user, cancellationToken);
            var response = MapToolResult(conversationId, toolResult, preferredIntent: "ACTION");

            await _conversations.AddMessageAsync(
                conversationId,
                "assistant",
                response.message,
                new { intent = response.intent, actions = response.actions },
                cancellationToken);

            return response;
        }

        public async Task<AssistantChatResponse> ChatAsync(
            AssistantChatRequest request,
            AssistantUserContext user,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(request.message))
                throw new ArgumentException("Message is required.");

            Guid? existingId = null;
            if (!string.IsNullOrWhiteSpace(request.conversationId) &&
                Guid.TryParse(request.conversationId, out var parsed))
            {
                existingId = parsed;
            }

            var conversationId = await _conversations.EnsureConversationAsync(
                existingId,
                user.OrganisationId,
                user.UserId,
                request.message,
                cancellationToken);

            user.ConversationId = conversationId;
            user.Language = request.context?.language ?? user.Language;
            user.ScreenId = request.context?.screenId ?? user.ScreenId;

            await _conversations.AddMessageAsync(
                conversationId,
                "user",
                request.message.Trim(),
                new { screenId = user.ScreenId, language = user.Language },
                cancellationToken);

            // 1) Operational intents: rooms / services / events (works offline).
            var operational = OperationalIntentResolver.TryResolve(request.message);
            if (operational != null)
            {
                if (!string.IsNullOrWhiteSpace(operational.Clarification))
                {
                    var clarify = new AssistantChatResponse
                    {
                        conversationId = conversationId.ToString(),
                        message = operational.Clarification,
                        intent = "ANSWER",
                        suggestions = DefaultSuggestions()
                    };
                    await SaveAssistant(conversationId, clarify, cancellationToken);
                    return clarify;
                }

                var opResult = await _tools.ExecuteAsync(
                    operational.ToolName,
                    operational.ArgumentsJson,
                    user,
                    confirmed: false,
                    cancellationToken);
                var opResponse = MapToolResult(conversationId, opResult, preferredIntent: "ACTION");
                await SaveAssistant(conversationId, opResponse, cancellationToken);
                return opResponse;
            }

            // 2) Deterministic navigation.
            var navScreen = NavigationRegistry.MatchFromMessage(request.message);
            if (navScreen != null)
            {
                var navObj = await _tools.ExecuteAsync(
                    "navigate_screen",
                    JsonSerializer.Serialize(new { screenId = navScreen.ScreenId }),
                    user,
                    confirmed: false,
                    cancellationToken);
                var navResult = navObj as NavigateToolResult;
                var navOk = navResult?.success == true;

                var navResponse = new AssistantChatResponse
                {
                    conversationId = conversationId.ToString(),
                    message = navOk
                        ? $"Opening {navScreen.Name} for you."
                        : (navResult?.message ?? "I could not open that screen."),
                    intent = "NAVIGATE",
                    actions = navOk
                        ? new List<AssistantActionDto>
                        {
                            new()
                            {
                                type = "NAVIGATE",
                                screenId = navScreen.ScreenId,
                                route = navScreen.Route,
                                label = $"Open {navScreen.Name}"
                            }
                        }
                        : new(),
                    suggestions = DefaultSuggestions()
                };

                await SaveAssistant(conversationId, navResponse, cancellationToken);
                return navResponse;
            }

            // 3) Knowledge + optional LLM tool calling.
            var knowledge = await _knowledge.SearchAsync(
                request.message,
                user.OrganisationId,
                user.Language,
                cancellationToken);

            var history = await _conversations.GetHistoryAsync(conversationId, 12, cancellationToken);
            if (history.Count > 0 &&
                string.Equals(history[^1].Role, "user", StringComparison.OrdinalIgnoreCase))
            {
                history = history.Take(history.Count - 1).ToList();
            }

            var toolDefs = _tools.GetTools().Select(t => new AIActionDefinition
            {
                Name = t.Name,
                Description = t.Description,
                ParametersJson = t.ParametersJson
            }).ToList();

            AIResponse aiResult;
            if (_ai.IsConfigured)
            {
                aiResult = await _ai.GenerateAsync(new AIRequest
                {
                    SystemPrompt = BuildSystemPrompt(knowledge, user),
                    UserMessage = request.message.Trim(),
                    History = history,
                    AvailableActions = toolDefs
                }, cancellationToken);
            }
            else
            {
                aiResult = BuildOfflineAnswer(request.message, knowledge);
            }

            var response = new AssistantChatResponse
            {
                conversationId = conversationId.ToString(),
                message = aiResult.Message,
                intent = aiResult.Intent,
                suggestions = DefaultSuggestions()
            };

            if (!string.IsNullOrWhiteSpace(aiResult.ToolName))
            {
                try
                {
                    var toolResult = await _tools.ExecuteAsync(
                        aiResult.ToolName!,
                        aiResult.ToolArguments,
                        user,
                        confirmed: false,
                        cancellationToken);
                    response = MapToolResult(
                        conversationId,
                        toolResult,
                        preferredIntent: aiResult.Intent,
                        fallbackMessage: aiResult.Message);
                }
                catch (Exception ex)
                {
                    response.message = $"I could not complete that action: {ex.Message}";
                    response.intent = "ANSWER";
                }
            }
            else if (!string.IsNullOrWhiteSpace(knowledge) &&
                     string.IsNullOrWhiteSpace(response.message))
            {
                response.message = knowledge;
                response.intent = "GUIDE";
            }

            if (string.IsNullOrWhiteSpace(response.message))
            {
                response.message =
                    "I can open screens, show available rooms, and help create rooms, services, or events. Try \"available rooms tomorrow\" or \"create service Haircut price 500\".";
            }

            await SaveAssistant(conversationId, response, cancellationToken);
            return response;
        }

        private AssistantChatResponse MapToolResult(
            Guid conversationId,
            object? toolResult,
            string preferredIntent = "ACTION",
            string? fallbackMessage = null)
        {
            var response = new AssistantChatResponse
            {
                conversationId = conversationId.ToString(),
                intent = preferredIntent,
                suggestions = DefaultSuggestions()
            };

            if (toolResult is NavigateToolResult nav && nav.success)
            {
                response.intent = "NAVIGATE";
                response.message = string.IsNullOrWhiteSpace(fallbackMessage) ? nav.message : fallbackMessage!;
                response.actions.Add(new AssistantActionDto
                {
                    type = "NAVIGATE",
                    screenId = nav.screenId,
                    route = nav.route,
                    label = string.IsNullOrWhiteSpace(nav.name) ? "Open screen" : $"Open {nav.name}"
                });
                return response;
            }

            if (toolResult is AssistantToolResult tool)
            {
                response.message = tool.message;
                if (tool.requiresConfirmation && !string.IsNullOrWhiteSpace(tool.confirmToken))
                {
                    response.intent = "CONFIRM";
                    response.message = tool.summary ?? tool.message;
                    response.actions.Add(new AssistantActionDto
                    {
                        type = "CONFIRM",
                        confirmToken = tool.confirmToken,
                        actionId = tool.actionId,
                        label = "Confirm"
                    });
                    response.actions.Add(new AssistantActionDto
                    {
                        type = "CANCEL",
                        label = "Cancel"
                    });
                    return response;
                }

                response.intent = tool.success ? "ACTION" : "ANSWER";
                if (string.Equals(tool.actionId, "list_available_rooms", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(tool.actionId, "create_room", StringComparison.OrdinalIgnoreCase))
                {
                    response.actions.Add(new AssistantActionDto
                    {
                        type = "NAVIGATE",
                        screenId = "hospitality",
                        route = "/organization/hospitality",
                        label = "Open hospitality"
                    });
                }
                else if (string.Equals(tool.actionId, "create_service", StringComparison.OrdinalIgnoreCase))
                {
                    response.actions.Add(new AssistantActionDto
                    {
                        type = "NAVIGATE",
                        screenId = "services",
                        route = "/organization/services",
                        label = "Open services"
                    });
                }
                else if (string.Equals(tool.actionId, "create_event", StringComparison.OrdinalIgnoreCase))
                {
                    response.actions.Add(new AssistantActionDto
                    {
                        type = "NAVIGATE",
                        screenId = "bookings",
                        route = "/organization/appointments?kind=events",
                        label = "Open events"
                    });
                }
                return response;
            }

            response.message = string.IsNullOrWhiteSpace(fallbackMessage)
                ? (toolResult == null ? "Done." : JsonSerializer.Serialize(toolResult))
                : fallbackMessage!;
            return response;
        }

        private async Task SaveAssistant(
            Guid conversationId,
            AssistantChatResponse response,
            CancellationToken cancellationToken)
        {
            await _conversations.AddMessageAsync(
                conversationId,
                "assistant",
                response.message,
                new { intent = response.intent, actions = response.actions },
                cancellationToken);
        }

        private static string BuildSystemPrompt(string knowledge, AssistantUserContext user)
        {
            var screens = string.Join(", ",
                NavigationRegistry.All.Select(s => $"{s.ScreenId} ({s.Name})"));

            return $"""
                You are Appointza's application assistant for business owners and staff.
                Help users understand and use Appointza. Prefer short, clear answers.
                Current screen: {user.ScreenId}. Language preference: {user.Language}.
                Never invent screens or routes. Allowed screen ids: {screens}.
                Use navigate_screen to open pages.
                Use list_available_rooms to show free rooms for a date.
                Use create_room, create_service, create_event when the user wants to create those records.
                Ask for missing required fields. Never claim success without a tool result.
                Never bypass permissions.

                Relevant documentation:
                {(string.IsNullOrWhiteSpace(knowledge) ? "(none)" : knowledge)}
                """;
        }

        private static AIResponse BuildOfflineAnswer(string message, string knowledge)
        {
            if (!string.IsNullOrWhiteSpace(knowledge))
            {
                var first = knowledge.Split('\n')
                    .Select(l => l.Trim())
                    .FirstOrDefault(l => l.Length > 3) ?? knowledge;
                if (first.Length > 3 && char.IsDigit(first[0]) && first[1] == '.')
                    first = first[2..].Trim();

                return new AIResponse { Message = first, Intent = "GUIDE" };
            }

            return new AIResponse
            {
                Message =
                    "I can open screens, list available rooms, and create rooms, services, or events. Try \"available rooms tomorrow\", \"create room 101\", \"create service Haircut price 500\", or \"create event Diwali Night on 2026-11-25\".",
                Intent = "ANSWER"
            };
        }

        private static List<string> DefaultSuggestions() => new()
        {
            "Available rooms tomorrow",
            "Create room 101",
            "Create service Haircut price 500",
            "Create event Diwali Night on 2026-11-25"
        };
    }
}
