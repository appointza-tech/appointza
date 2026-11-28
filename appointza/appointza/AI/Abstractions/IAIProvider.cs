using appointza.AI.Models;

namespace appointza.AI.Abstractions
{
    public interface IAIProvider
    {
        bool IsConfigured { get; }

        Task<AIResponse> GenerateAsync(
            AIRequest request,
            CancellationToken cancellationToken = default);
    }
}
