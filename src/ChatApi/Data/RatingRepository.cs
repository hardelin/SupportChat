using ChatApi.Domain;

using Npgsql;

namespace ChatApi.Data;

/// <summary>
///  SQL по оценке CSAT: одна запись на диалог.
/// </summary>
public sealed class RatingRepository
{
    public async Task<Rating> UpsertAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid conversationId,
        short score,
        string? comment,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO support_chat.ratings (conversation_id, score, comment)
            VALUES (@conversation_id, @score, @comment)
            ON CONFLICT (conversation_id) DO UPDATE
            SET score = EXCLUDED.score,
                comment = EXCLUDED.comment,
                created_at = now()
            RETURNING score, comment, created_at
            """;
        await using NpgsqlCommand command = new(sql, connection, transaction);
        command.Parameters.AddWithValue("conversation_id", conversationId);
        command.Parameters.AddWithValue("score", score);
        command.Parameters.AddWithValue("comment", (object?)comment ?? DBNull.Value);

        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return new Rating(
            conversationId,
            reader.GetInt16(0),
            reader.GetNullableString(1),
            reader.GetFieldValue<DateTimeOffset>(2));
    }
}