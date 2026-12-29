using System.Text.Json.Serialization;

namespace appointza.AI.Models
{
    public class AssistantChatRequest
    {
        [JsonPropertyName("conversationId")]
        public string? conversationId { get; set; }
        [JsonPropertyName("message")]
        public string message { get; set; } = "";
        [JsonPropertyName("context")]
        public AssistantClientContext? context { get; set; }
    }

    public class AssistantClientContext
    {
        public string screenId { get; set; } = "unknown";
        public string language { get; set; } = "en";
        public string? currentUrl { get; set; }
    }

    public class AssistantChatResponse
    {
        public string conversationId { get; set; } = "";
        public string message { get; set; } = "";
        public string intent { get; set; } = "ANSWER";
        public List<AssistantActionDto> actions { get; set; } = new();
        public List<string> suggestions { get; set; } = new();
        /// <summary>Set when a confirmed create_service/create_event/create_room was the organisation's first catalog item.</summary>
        public BusinessActivationDto? businessActivation { get; set; }
    }

    public class BusinessActivationDto
    {
        public bool is_first_catalog_item { get; set; }
        public string first_item_type { get; set; } = "";
        public long org_id { get; set; }
        public long location_id { get; set; }
    }

    public class AssistantActionDto
    {
        [JsonPropertyName("type")]
        public string type { get; set; } = "";
        [JsonPropertyName("screenId")]
        public string? screenId { get; set; }
        [JsonPropertyName("route")]
        public string? route { get; set; }
        [JsonPropertyName("label")]
        public string label { get; set; } = "";
        /// <summary>For type=CONFIRM — server pending action token.</summary>
        [JsonPropertyName("confirmToken")]
        public string? confirmToken { get; set; }
        [JsonPropertyName("actionId")]
        public string? actionId { get; set; }
    }

    public class AssistantConfirmRequest
    {
        [JsonPropertyName("conversationId")]
        public string? conversationId { get; set; }
        [JsonPropertyName("confirmToken")]
        public string confirmToken { get; set; } = "";
    }

    public class AssistantStatusResponse
    {
        public bool enabled { get; set; }
        public bool aiConfigured { get; set; }
        public string assistantName { get; set; } = "Appointza Assistant";
        public string provider { get; set; } = "";
    }

    public class AssistantScreenDto
    {
        public string screenId { get; set; } = "";
        public string name { get; set; } = "";
        public string description { get; set; } = "";
        public string route { get; set; } = "";
        public List<string> keywords { get; set; } = new();
    }

    public class AssistantFeedbackRequest
    {
        public string conversationId { get; set; } = "";
        public long? messageId { get; set; }
        public int rating { get; set; }
        public string? comments { get; set; }
    }

    public class AssistantConversationSummary
    {
        public string id { get; set; } = "";
        public string? title { get; set; }
        public string status { get; set; } = "active";
        public DateTime updatedAt { get; set; }
    }

    public class AssistantConversationDetail
    {
        public string id { get; set; } = "";
        public string? title { get; set; }
        public List<AssistantMessageDto> messages { get; set; } = new();
    }

    public class AssistantMessageDto
    {
        public long id { get; set; }
        public string role { get; set; } = "";
        public string content { get; set; } = "";
        public DateTime createdAt { get; set; }
    }

    public class AIRequest
    {
        public string SystemPrompt { get; set; } = "";
        public string UserMessage { get; set; } = "";
        public List<AIMessage> History { get; set; } = new();
        public List<AIActionDefinition> AvailableActions { get; set; } = new();
    }

    public class AIMessage
    {
        public string Role { get; set; } = "";
        public string Content { get; set; } = "";
    }

    public class AIResponse
    {
        public string Message { get; set; } = "";
        public string? ToolCallId { get; set; }
        public string? ToolName { get; set; }
        public string? ToolArguments { get; set; }
        public string Intent { get; set; } = "ANSWER";
    }

    public class AIActionDefinition
    {
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public string ParametersJson { get; set; } = "{}";
    }

    public class AssistantUserContext
    {
        public long UserId { get; set; }
        public long OrganisationId { get; set; }
        public long OrganisationLocationId { get; set; }
        public string Language { get; set; } = "en";
        public string ScreenId { get; set; } = "unknown";
        public Guid? ConversationId { get; set; }
    }

    public class AssistantScreenDefinition
    {
        public string ScreenId { get; set; } = "";
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public string Route { get; set; } = "";
        public string[] Keywords { get; set; } = Array.Empty<string>();
        public string? PermissionCode { get; set; }
    }

    public class NavigateToolResult
    {
        public bool success { get; set; }
        public string? screenId { get; set; }
        public string? route { get; set; }
        public string? name { get; set; }
        public string message { get; set; } = "";
    }

    public class AssistantToolResult
    {
        public bool success { get; set; }
        public string message { get; set; } = "";
        public bool requiresConfirmation { get; set; }
        public string? confirmToken { get; set; }
        public string? actionId { get; set; }
        public string? summary { get; set; }
        public object? data { get; set; }
        /// <summary>Business activation info for catalog creates (analytics only).</summary>
        public BusinessActivationDto? businessActivation { get; set; }
    }

    public class PendingAssistantAction
    {
        public string Token { get; set; } = "";
        public string ActionId { get; set; } = "";
        public string ArgumentsJson { get; set; } = "{}";
        public long UserId { get; set; }
        public long OrganisationId { get; set; }
        public Guid? ConversationId { get; set; }
        public string Summary { get; set; } = "";
        public DateTime ExpiresAtUtc { get; set; }
    }

    /// <summary>Optional AI settings under ApplicationSettings:AI</summary>
    public class AISettings
    {
        public string Provider { get; set; } = "OpenAI";
        public string Model { get; set; } = "gpt-4o-mini";
        public string ApiKey { get; set; } = "";
        public string BaseUrl { get; set; } = "https://api.openai.com/v1";
        public bool Enabled { get; set; } = true;
        public string AssistantName { get; set; } = "Appointza Assistant";
    }
}
