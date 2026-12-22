using ChatApi.Domain;

using Npgsql;

namespace ChatApi.Data;

/// <summary>
///  SQL по диалогам: проекция, очередь, смена статуса.
/// </summary>
public sealed class ConversationRepository
{
    private const string SelectProjection = """
        c.id,
        c.status::text,
        c.resolution::text,
        c.assigned_operator_id,
        o.display_name,
        c.source_url,
        c.created_at,
        c.updated_at,
        c.closed_at,
        lm.text,
        lm.author_type::text,
        lm.created_at,
        r.score,
        r.comment,
        r.created_at
        """;

    private const string SelectFrom = """
        FROM support_chat.conversations c
        LEFT JOIN support_chat.operators o ON o.id = c.assigned_operator_id
        LEFT JOIN LATERAL (
            SELECT left(m.body, 120) AS text, m.author_type, m.created_at
            FROM support_chat.messages m
            WHERE m.conversation_id = c.id AND m.author_type <> 'system'
            ORDER BY m.message_no DESC
            LIMIT 1
        ) lm ON true
        LEFT JOIN support_chat.ratings r ON r.conversation_id = c.id
        """;

    public async Task<Conversation?> GetByIdAsync(
        NpgsqlConnection connection,
        Guid conversationId,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
    {
        string sql = $"SELECT {SelectProjection} {SelectFrom} WHERE c.id = @id";
        await using NpgsqlCommand command = new(sql, connection, transaction);
        command.Parameters.AddWithValue("id", conversationId);

        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadConversation(reader) : null;
    }

    public async Task<IReadOnlyList<Conversation>> ListAsync(
        NpgsqlConnection connection,
        ConversationStatus? status,
        bool assignedToMe,
        Guid operatorId,
        int limit,
        ConversationCursor? after,
        CancellationToken cancellationToken)
    {
        List<string> conditions = new();
        if (status is not null)
        {
            conditions.Add("c.status = @status::support_chat.conversation_status");
        }

        if (assignedToMe)
        {
            conditions.Add("c.assigned_operator_id = @operator_id");
        }

        if (after is not null)
        {
            // Ключ курсора: сначала waiting-диалоги по created_at ASC, затем
            // остальные по updated_at DESC. Сравнение по кортежу исключает
            // повторную выдачу строк и позволяет обойтись без OFFSET.
            conditions.Add("""
                (
                    CASE WHEN c.status = 'waiting' THEN 0 ELSE 1 END > @after_group
                    OR (
                        CASE WHEN c.status = 'waiting' THEN 0 ELSE 1 END = @after_group
                        AND (
                            (@after_group = 0
                                AND (c.created_at > @after_created_at
                                    OR (c.created_at = @after_created_at AND c.id > @after_id)))
                            OR (@after_group = 1
                                AND (c.updated_at < @after_updated_at
                                    OR (c.updated_at = @after_updated_at AND c.id > @after_id)))
                        )
                    )
                )
                """);
        }

        string where = conditions.Count == 0 ? string.Empty : $"WHERE {string.Join(" AND ", conditions)}";
        string sql = $"""
            SELECT {SelectProjection}
            {SelectFrom}
            {where}
            ORDER BY
                CASE WHEN c.status = 'waiting' THEN 0 ELSE 1 END,
                CASE WHEN c.status = 'waiting' THEN c.created_at END ASC,
                CASE WHEN c.status <> 'waiting' THEN c.updated_at END DESC,
                c.id
            LIMIT @limit
            """;

        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("limit", limit);
        command.Parameters.AddWithValue("operator_id", operatorId);
        if (status is not null)
        {
            command.Parameters.AddWithValue("status", status.Value.ToDb());
        }

        if (after is not null)
        {
            command.Parameters.AddWithValue("after_group", after.Group);
            command.Parameters.AddWithValue("after_created_at", after.CreatedAt);
            command.Parameters.AddWithValue("after_updated_at", after.UpdatedAt);
            command.Parameters.AddWithValue("after_id", after.Id);
        }

        List<Conversation> items = new();
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(ReadConversation(reader));
        }

        return items;
    }

    public async Task CreateAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid conversationId,
        string? sourceUrl,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO support_chat.conversations (id, source_url)
            VALUES (@id, @source_url)
            """;
        await using NpgsqlCommand command = new(sql, connection, transaction);
        command.Parameters.AddWithValue("id", conversationId);
        command.Parameters.AddWithValue("source_url", (object?)sourceUrl ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<bool> TryTakeAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid conversationId,
        Guid operatorId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE support_chat.conversations
            SET status = 'active', assigned_operator_id = @operator_id
            WHERE id = @id AND status = 'waiting' AND assigned_operator_id IS NULL
            """;
        await using NpgsqlCommand command = new(sql, connection, transaction);
        command.Parameters.AddWithValue("id", conversationId);
        command.Parameters.AddWithValue("operator_id", operatorId);
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    public async Task<bool> TryCloseAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid conversationId,
        ResolutionType resolution,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE support_chat.conversations
            SET status = 'closed', resolution = @resolution::support_chat.resolution_type, closed_at = now()
            WHERE id = @id AND status <> 'closed'
            """;
        await using NpgsqlCommand command = new(sql, connection, transaction);
        command.Parameters.AddWithValue("id", conversationId);
        command.Parameters.AddWithValue("resolution", resolution.ToDb());
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    public async Task TouchAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        const string sql = "UPDATE support_chat.conversations SET updated_at = now() WHERE id = @id";
        await using NpgsqlCommand command = new(sql, connection, transaction);
        command.Parameters.AddWithValue("id", conversationId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<int> GetQueuePositionAsync(
        NpgsqlConnection connection,
        DateTimeOffset createdAt,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT count(*)
            FROM support_chat.conversations
            WHERE status = 'waiting' AND created_at < @created_at
            """;
        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("created_at", createdAt);
        long before = (long)(await command.ExecuteScalarAsync(cancellationToken) ?? 0L);
        return checked((int)before + 1);
    }

    public async Task<double?> GetAverageFirstResponseSecondsAsync(
        NpgsqlConnection connection,
        CancellationToken cancellationToken)
    {
        const string sql = """
            WITH recent AS (
                SELECT c.id, c.created_at
                FROM support_chat.conversations c
                WHERE c.status = 'closed' AND c.closed_at IS NOT NULL
                ORDER BY c.closed_at DESC
                LIMIT 20
            )
            SELECT avg(EXTRACT(EPOCH FROM (first_reply.first_at - recent.created_at)))
            FROM recent
            JOIN LATERAL (
                SELECT min(m.created_at) AS first_at
                FROM support_chat.messages m
                WHERE m.conversation_id = recent.id AND m.author_type = 'operator'
            ) first_reply ON first_reply.first_at IS NOT NULL
            """;
        await using NpgsqlCommand command = new(sql, connection);
        object? value = await command.ExecuteScalarAsync(cancellationToken);
        return value is null or DBNull ? null : Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture);
    }

    public async Task<IReadOnlyList<InactiveConversation>> FindInactiveAsync(
        NpgsqlConnection connection,
        TimeSpan inactivity,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT id, status::text
            FROM support_chat.conversations
            WHERE status <> 'closed' AND updated_at < now() - @inactivity
            ORDER BY updated_at
            """;
        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("inactivity", inactivity);

        List<InactiveConversation> items = new();
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(new InactiveConversation(
                reader.GetGuid(0),
                EnumText.ParseStatus(reader.GetString(1))));
        }

        return items;
    }

    public async Task<int> DeleteClosedBeforeAsync(
        NpgsqlConnection connection,
        TimeSpan retention,
        CancellationToken cancellationToken)
    {
        const string sql = """
            DELETE FROM support_chat.conversations
            WHERE status = 'closed' AND closed_at < now() - @retention
            """;
        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("retention", retention);
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<bool> TryCloseInactiveAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid conversationId,
        TimeSpan inactivity,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE support_chat.conversations
            SET status = 'closed', resolution = 'unresolved', closed_at = now()
            WHERE id = @id AND status <> 'closed' AND updated_at < now() - @inactivity
            """;
        await using NpgsqlCommand command = new(sql, connection, transaction);
        command.Parameters.AddWithValue("id", conversationId);
        command.Parameters.AddWithValue("inactivity", inactivity);
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    private static Conversation ReadConversation(NpgsqlDataReader reader)
    {
        int index = 0;
        Guid id = reader.GetGuid(index++);
        ConversationStatus status = EnumText.ParseStatus(reader.GetString(index++));
        string? resolutionText = reader.GetNullableString(index++);
        Guid? operatorId = reader.GetNullableGuid(index++);
        string? operatorName = reader.GetNullableString(index++);
        string? sourceUrl = reader.GetNullableString(index++);
        DateTimeOffset createdAt = reader.GetFieldValue<DateTimeOffset>(index++);
        DateTimeOffset updatedAt = reader.GetFieldValue<DateTimeOffset>(index++);
        DateTimeOffset? closedAt = reader.GetNullableTimestamp(index++);
        string? previewText = reader.GetNullableString(index++);
        string? previewAuthor = reader.GetNullableString(index++);
        DateTimeOffset? previewCreatedAt = reader.GetNullableTimestamp(index++);
        short? ratingScore = reader.GetNullableInt16(index++);
        string? ratingComment = reader.GetNullableString(index++);
        DateTimeOffset? ratingCreatedAt = reader.GetNullableTimestamp(index);

        MessagePreview? preview = previewText is null || previewAuthor is null || previewCreatedAt is null
            ? null
            : new MessagePreview(previewText, EnumText.ParseAuthorType(previewAuthor), previewCreatedAt.Value);

        Rating? rating = ratingScore is null || ratingCreatedAt is null
            ? null
            : new Rating(id, ratingScore.Value, ratingComment, ratingCreatedAt.Value);

        return new Conversation(
            id,
            status,
            resolutionText is null ? null : EnumText.ParseResolution(resolutionText),
            operatorId,
            operatorName,
            sourceUrl,
            createdAt,
            updatedAt,
            closedAt,
            preview,
            rating);
    }
}