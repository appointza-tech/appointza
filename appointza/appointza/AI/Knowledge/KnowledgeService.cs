using appointza.AI.Abstractions;
using appointza.Utils;
using System.Text;

namespace appointza.AI.Knowledge
{
    public sealed class KnowledgeService : IKnowledgeService
    {
        private readonly IDbProvider _dbProvider;

        public KnowledgeService(IDbProvider dbProvider)
        {
            _dbProvider = dbProvider;
        }

        public async Task<string> SearchAsync(
            string question,
            long organisationId,
            string language = "en",
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(question))
                return "";

            var sb = new StringBuilder();
            try
            {
                using var db = await _dbProvider.GetDb();
                await db.Connect();

                // Prefer language match, then any language; global (NULL org) or this org.
                var cmd = db.GetCommand(@"
                    SELECT chunk_text, metadata
                    FROM ai_assistant_knowledge_chunks c
                    JOIN ai_assistant_knowledge k ON k.id = c.knowledge_id
                    WHERE k.enabled = TRUE
                      AND (c.organisation_id IS NULL OR c.organisation_id = @organisation_id)
                      AND (
                        to_tsvector('english', c.chunk_text) @@ plainto_tsquery('english', @q)
                        OR c.chunk_text ILIKE '%' || @q_like || '%'
                        OR k.title ILIKE '%' || @q_like || '%'
                      )
                    ORDER BY
                      CASE WHEN k.language = @language THEN 0 ELSE 1 END,
                      ts_rank(to_tsvector('english', c.chunk_text), plainto_tsquery('english', @q)) DESC
                    LIMIT 5");

                db.AddParameter(cmd, "organisation_id", DbTypes.Types.Long).Value = organisationId;
                db.AddParameter(cmd, "q", DbTypes.Types.String).Value = question;
                db.AddParameter(cmd, "q_like", DbTypes.Types.String).Value = question.Trim();
                db.AddParameter(cmd, "language", DbTypes.Types.String).Value =
                    string.IsNullOrWhiteSpace(language) ? "en" : language;

                using var reader = await db.Execute(cmd);
                var i = 0;
                while (await reader.ReadAsync(cancellationToken))
                {
                    i++;
                    var text = reader["chunk_text"] == DBNull.Value
                        ? ""
                        : reader["chunk_text"].ToString();
                    if (!string.IsNullOrWhiteSpace(text))
                        sb.AppendLine($"{i}. {text.Trim()}");
                }
            }
            catch
            {
                // Tables may not exist yet — return empty so orchestrator can still navigate.
            }

            return sb.ToString().Trim();
        }
    }
}
