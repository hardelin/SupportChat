using ChatApi.Domain;

using Npgsql;

namespace ChatApi.Data;

/// <summary>
///  SQL по опубликованным статьям базы знаний.
/// </summary>
public sealed class ArticleRepository
{
    public async Task<IReadOnlyList<KnowledgeArticleSummary>> SearchPublishedAsync(
        NpgsqlConnection connection,
        string query,
        int limit,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT id, slug, title, summary, url
            FROM support_chat.knowledge_articles
            WHERE is_published
              AND search_vector @@ plainto_tsquery('russian', @query)
            ORDER BY ts_rank(search_vector, plainto_tsquery('russian', @query)) DESC, updated_at DESC
            LIMIT @limit
            """;
        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("query", query);
        command.Parameters.AddWithValue("limit", limit);

        List<KnowledgeArticleSummary> items = new();
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(new KnowledgeArticleSummary(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4)));
        }

        return items;
    }

    public async Task<KnowledgeArticle?> GetPublishedByIdAsync(
        NpgsqlConnection connection,
        Guid articleId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT id, slug, title, summary, url, body_markdown, is_published, updated_at
            FROM support_chat.knowledge_articles
            WHERE id = @id AND is_published
            """;
        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("id", articleId);

        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new KnowledgeArticle(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5),
                reader.GetBoolean(6),
                reader.GetFieldValue<DateTimeOffset>(7))
            : null;
    }
}