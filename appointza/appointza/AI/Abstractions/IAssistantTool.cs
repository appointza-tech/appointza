using System.Text.Json;
using appointza.AI.Models;

namespace appointza.AI.Abstractions
{
    public interface IAssistantTool
    {
        string Name { get; }
        string Description { get; }
        string ParametersJson { get; }
        bool RequiresConfirmation { get; }

        Task<object> ExecuteAsync(
            JsonElement arguments,
            AssistantUserContext context,
            CancellationToken cancellationToken = default);
    }

    public interface IToolDispatcher
    {
        IReadOnlyList<IAssistantTool> GetTools();

        Task<object?> ExecuteAsync(
            string toolName,
            string? argumentsJson,
            AssistantUserContext context,
            bool confirmed = false,
            CancellationToken cancellationToken = default);

        Task<object?> ConfirmAsync(
            string confirmToken,
            AssistantUserContext context,
            CancellationToken cancellationToken = default);
    }
}
