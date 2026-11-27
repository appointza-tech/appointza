namespace appointza.AI.Abstractions
{
    public interface IKnowledgeService
    {
        Task<string> SearchAsync(
            string question,
            long organisationId,
            string language = "en",
            CancellationToken cancellationToken = default);
    }
}
