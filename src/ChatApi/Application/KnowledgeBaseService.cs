using ChatApi.Data;
using ChatApi.Domain;

using Npgsql;

namespace ChatApi.Application;

/// <summary>
///  Поиск и чтение опубликованных статей базы знаний.
/// </summary>
public sealed class KnowledgeBaseService(Database database, ArticleRepository articles)
{
    public async Task<IReadOnlyList<KnowledgeArticleSummary>> SearchAsync(
        string? queryValue,
        int limit,
        CancellationToken cancellationToken)
    {
        string query = (queryValue ?? string.Empty).Trim();
        if (query.Length < 2)
        {
            throw ApiException.Validation("query", "Введите не менее 2 символов.");
        }

        if (query.Length > 500)
        {
            throw ApiException.Validation("query", "Не более 500 символов.");
        }

        await using NpgsqlConnection connection = await database.OpenAsync(cancellationToken);
        return await articles.SearchPublishedAsync(connection, query, limit, cancellationToken);
    }

    public async Task<KnowledgeArticle> GetAsync(Guid articleId, CancellationToken cancellationToken)
    {
        await using NpgsqlConnection connection = await database.OpenAsync(cancellationToken);
        return await articles.GetPublishedByIdAsync(connection, articleId, cancellationToken)
            ?? throw ApiException.NotFound("Статья не найдена.");
    }
}