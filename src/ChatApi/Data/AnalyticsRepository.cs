using ChatApi.Domain;

using Npgsql;

namespace ChatApi.Data;

/// <summary>
///  SQL по журналу событий аналитики.
/// </summary>
public sealed class AnalyticsRepository
{
    public async Task AppendAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid conversationId,
        AnalyticsEventType eventType,
        Guid? operatorId,
        Guid? messageId,
        short? score,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO support_chat.analytics_events
                (conversation_id, event_type, operator_id, message_id, score)
            VALUES
                (@conversation_id, @event_type::support_chat.analytics_event_type,
                 @operator_id, @message_id, @score)
            """;
        await using NpgsqlCommand command = new(sql, connection, transaction);
        command.Parameters.AddWithValue("conversation_id", conversationId);
        command.Parameters.AddWithValue("event_type", eventType.ToDb());
        command.Parameters.AddWithValue("operator_id", (object?)operatorId ?? DBNull.Value);
        command.Parameters.AddWithValue("message_id", (object?)messageId ?? DBNull.Value);
        command.Parameters.AddWithValue("score", (object?)score ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}