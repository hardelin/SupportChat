using ChatApi.Domain;

using Npgsql;

namespace ChatApi.Data;

/// <summary>
///  SQL по сообщениям диалога и after-пагинации.
/// </summary>
public sealed class MessageRepository
{
    public async Task<Message> AddAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid conversationId,
        MessageAuthorType authorType,
        string authorName,
        Guid? authorOperatorId,
        string text,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO support_chat.messages
                (conversation_id, author_type, author_name, author_operator_id, body)
            VALUES
                (@conversation_id, @author_type::support_chat.message_author_type,
                 @author_name, @author_operator_id, @body)
            RETURNING id, message_no, created_at
            """;
        await using NpgsqlCommand command = new(sql, connection, transaction);
        command.Parameters.AddWithValue("conversation_id", conversationId);
        command.Parameters.AddWithValue("author_type", authorType.ToDb());
        command.Parameters.AddWithValue("author_name", authorName);
        command.Parameters.AddWithValue("author_operator_id", (object?)authorOperatorId ?? DBNull.Value);
        command.Parameters.AddWithValue("body", text);

        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        Guid id = reader.GetGuid(0);
        long messageNo = reader.GetInt64(1);
        DateTimeOffset createdAt = reader.GetFieldValue<DateTimeOffset>(2);
        return new Message(id, conversationId, authorType, authorName, authorOperatorId, text, messageNo, createdAt);
    }

    public Task<Message> AddSystemAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid conversationId,
        string text,
        CancellationToken cancellationToken) =>
        AddAsync(
            connection,
            transaction,
            conversationId,
            MessageAuthorType.System,
            "Система",
            null,
            text,
            cancellationToken);

    public async Task<bool> HasOperatorMessageAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT EXISTS (
                SELECT 1
                FROM support_chat.messages
                WHERE conversation_id = @conversation_id
                  AND author_type = 'operator'
            )
            """;
        await using NpgsqlCommand command = new(sql, connection, transaction);
        command.Parameters.AddWithValue("conversation_id", conversationId);
        object? value = await command.ExecuteScalarAsync(cancellationToken);
        return value is true;
    }

    public async Task<IReadOnlyList<Message>> ListAsync(
        NpgsqlConnection connection,
        Guid conversationId,
        long? afterMessageNo,
        int limit,
        CancellationToken cancellationToken)
    {
        // Без after возвращаем последние limit сообщений: при открытии чата
        // не нужно загружать всю историю. С after — следующие по порядку.
        string sql = afterMessageNo is null
            ? """
                SELECT id, conversation_id, author_type::text, author_name,
                       author_operator_id, body, message_no, created_at
                FROM (
                    SELECT id, conversation_id, author_type, author_name,
                           author_operator_id, body, message_no, created_at
                    FROM support_chat.messages
                    WHERE conversation_id = @conversation_id
                    ORDER BY message_no DESC
                    LIMIT @limit
                ) recent
                ORDER BY message_no
                """
            : """
                SELECT id, conversation_id, author_type::text, author_name,
                       author_operator_id, body, message_no, created_at
                FROM support_chat.messages
                WHERE conversation_id = @conversation_id AND message_no > @after_no
                ORDER BY message_no
                LIMIT @limit
                """;
        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("conversation_id", conversationId);
        command.Parameters.AddWithValue("limit", limit);
        if (afterMessageNo is not null)
        {
            command.Parameters.AddWithValue("after_no", afterMessageNo.Value);
        }

        List<Message> items = new();
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(new Message(
                reader.GetGuid(0),
                reader.GetGuid(1),
                EnumText.ParseAuthorType(reader.GetString(2)),
                reader.GetString(3),
                reader.GetNullableGuid(4),
                reader.GetString(5),
                reader.GetInt64(6),
                reader.GetFieldValue<DateTimeOffset>(7)));
        }

        return items;
    }

    public async Task<long?> FindMessageNoAsync(
        NpgsqlConnection connection,
        Guid conversationId,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT message_no
            FROM support_chat.messages
            WHERE id = @id AND conversation_id = @conversation_id
            """;
        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("id", messageId);
        command.Parameters.AddWithValue("conversation_id", conversationId);
        object? value = await command.ExecuteScalarAsync(cancellationToken);
        return value is null or DBNull ? null : Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture);
    }
}