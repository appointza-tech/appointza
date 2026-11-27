using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using appointza.AI.Abstractions;
using appointza.AI.Models;

namespace appointza.AI.Providers
{
    public sealed class OpenAIProvider : IAIProvider
    {
        private readonly HttpClient _http;
        private readonly AISettings _settings;

        public OpenAIProvider(HttpClient http, AISettings settings)
        {
            _http = http;
            _settings = settings ?? new AISettings();
        }

        public bool IsConfigured =>
            !string.IsNullOrWhiteSpace(_settings.ApiKey) && _settings.Enabled;

        public async Task<AIResponse> GenerateAsync(
            AIRequest request,
            CancellationToken cancellationToken = default)
        {
            if (!IsConfigured)
            {
                return new AIResponse
                {
                    Message = "AI provider is not configured. Navigation and help docs still work.",
                    Intent = "ANSWER"
                };
            }

            var tools = request.AvailableActions.Select(a => new
            {
                type = "function",
                function = new
                {
                    name = a.Name,
                    description = a.Description,
                    parameters = string.IsNullOrWhiteSpace(a.ParametersJson)
                        ? JsonDocument.Parse("{}").RootElement
                        : JsonDocument.Parse(a.ParametersJson).RootElement
                }
            }).ToList();

            var messages = new List<object>
            {
                new { role = "system", content = request.SystemPrompt }
            };
            foreach (var h in request.History)
            {
                var role = h.Role is "assistant" or "user" or "system" ? h.Role : "user";
                messages.Add(new { role, content = h.Content });
            }
            messages.Add(new { role = "user", content = request.UserMessage });

            var payload = new Dictionary<string, object?>
            {
                ["model"] = string.IsNullOrWhiteSpace(_settings.Model) ? "gpt-4o-mini" : _settings.Model,
                ["messages"] = messages,
                ["temperature"] = 0.2
            };
            if (tools.Count > 0)
            {
                payload["tools"] = tools;
                payload["tool_choice"] = "auto";
            }

            using var httpReq = new HttpRequestMessage(
                HttpMethod.Post,
                $"{_settings.BaseUrl.TrimEnd('/')}/chat/completions");
            httpReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.ApiKey);
            httpReq.Content = new StringContent(
                JsonSerializer.Serialize(payload),
                Encoding.UTF8,
                "application/json");

            using var httpRes = await _http.SendAsync(httpReq, cancellationToken);
            var body = await httpRes.Content.ReadAsStringAsync(cancellationToken);
            if (!httpRes.IsSuccessStatusCode)
            {
                return new AIResponse
                {
                    Message = "I could not reach the AI service right now. Please try again shortly.",
                    Intent = "ANSWER"
                };
            }

            using var doc = JsonDocument.Parse(body);
            var choice = doc.RootElement.GetProperty("choices")[0].GetProperty("message");
            var content = choice.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.String
                ? c.GetString() ?? ""
                : "";

            if (choice.TryGetProperty("tool_calls", out var toolCalls) &&
                toolCalls.ValueKind == JsonValueKind.Array &&
                toolCalls.GetArrayLength() > 0)
            {
                var call = toolCalls[0];
                var id = call.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
                var fn = call.GetProperty("function");
                var name = fn.GetProperty("name").GetString();
                var args = fn.TryGetProperty("arguments", out var aEl) ? aEl.GetString() : "{}";
                return new AIResponse
                {
                    Message = content,
                    ToolCallId = id,
                    ToolName = name,
                    ToolArguments = args,
                    Intent = "ACTION"
                };
            }

            return new AIResponse
            {
                Message = string.IsNullOrWhiteSpace(content)
                    ? "How can I help you with Appointza?"
                    : content,
                Intent = "ANSWER"
            };
        }
    }

    /// <summary>Bound from ApplicationSettings:AI.</summary>
    public class ApplicationEnvironmentAI
    {
        public string Provider { get; set; } = "OpenAI";
        public string Model { get; set; } = "gpt-4o-mini";
        public string ApiKey { get; set; } = "";
        public string BaseUrl { get; set; } = "https://api.openai.com/v1";
        public bool Enabled { get; set; } = true;
        public string AssistantName { get; set; } = "Appointza Assistant";

        public AISettings ToSettings() => new()
        {
            Provider = Provider,
            Model = Model,
            ApiKey = ApiKey,
            BaseUrl = BaseUrl,
            Enabled = Enabled,
            AssistantName = AssistantName
        };
    }
}
