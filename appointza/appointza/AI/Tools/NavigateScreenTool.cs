using System.Text.Json;
using appointza.AI.Abstractions;
using appointza.AI.Models;
using appointza.AI.Navigation;

namespace appointza.AI.Tools
{
    public sealed class NavigateScreenTool : IAssistantTool
    {
        public string Name => "navigate_screen";
        public bool RequiresConfirmation => false;

        public string Description =>
            "Open a registered Appointza screen for the user. Use when they ask to open, show, or go to a page.";

        public string ParametersJson => """
            {
              "type": "object",
              "properties": {
                "screenId": {
                  "type": "string",
                  "description": "Registered screen id such as clients, bookings, services, dashboard, crm, reports, profile"
                }
              },
              "required": ["screenId"]
            }
            """;

        public Task<object> ExecuteAsync(
            JsonElement arguments,
            AssistantUserContext context,
            CancellationToken cancellationToken = default)
        {
            string? screenId = null;
            if (arguments.ValueKind == JsonValueKind.Object &&
                arguments.TryGetProperty("screenId", out var prop))
            {
                screenId = prop.GetString();
            }

            var screen = NavigationRegistry.FindById(screenId ?? "");
            if (screen == null)
            {
                return Task.FromResult<object>(new NavigateToolResult
                {
                    success = false,
                    message = "That screen is not registered. Ask me to open customers, bookings, services, CRM, reports, or settings."
                });
            }

            return Task.FromResult<object>(new NavigateToolResult
            {
                success = true,
                screenId = screen.ScreenId,
                route = screen.Route,
                name = screen.Name,
                message = $"Opening {screen.Name}."
            });
        }
    }
}
