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

    public async Task<MetricsSnapshot> GetMetricsAsync(
        NpgsqlConnection connection,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        const string sql = """
            WITH closed_in_period AS (
                SELECT c.id, c.resolution
                FROM support_chat.conversations c
                WHERE c.status = 'closed'
                  AND c.closed_at >= @from
                  AND c.closed_at < @to
            ),
            closed_stats AS (
                SELECT
                    count(*)::int AS closed_count,
                    count(*) FILTER (WHERE c.resolution = 'knowledge-base')::int
                        AS knowledge_base_count,
                    count(*) FILTER (
                        WHERE EXISTS (
                            SELECT 1
                            FROM support_chat.ratings r
                            WHERE r.conversation_id = c.id
                        )
                    )::int AS rated_count
                FROM closed_in_period c
            ),
            rating_stats AS (
                SELECT
                    count(*)::int AS ratings_count,
                    avg(r.score)::double precision AS average_csat
                FROM support_chat.ratings r
                WHERE r.created_at >= @from
                  AND r.created_at < @to
            ),
            first_responses AS (
                SELECT
                    EXTRACT(EPOCH FROM (min(m.created_at) - c.created_at))::double precision
                        AS seconds
                FROM support_chat.conversations c
                JOIN support_chat.messages m
                  ON m.conversation_id = c.id
                 AND m.author_type = 'operator'
                WHERE c.status = 'closed'
                  AND c.closed_at >= @from
                  AND c.closed_at < @to
                GROUP BY c.id, c.created_at
            ),
            first_response_stats AS (
                SELECT
                    avg(seconds) AS average_seconds,
                    percentile_cont(0.95) WITHIN GROUP (ORDER BY seconds) AS p95_seconds
                FROM first_responses
            )
            SELECT
                (SELECT count(*)::int
                 FROM support_chat.conversations
                 WHERE status IN ('waiting', 'active')) AS active_conversations,
                (SELECT count(*)::int
                 FROM support_chat.conversations
                 WHERE status = 'waiting') AS queue_length,
                cs.closed_count,
                cs.knowledge_base_count,
                cs.rated_count,
                rs.ratings_count,
                rs.average_csat,
                fr.average_seconds,
                fr.p95_seconds
            FROM closed_stats cs
            CROSS JOIN rating_stats rs
            CROSS JOIN first_response_stats fr
            """;
        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("from", from);
        command.Parameters.AddWithValue("to", to);

        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return new MetricsSnapshot(
            reader.GetInt32(0),
            reader.GetInt32(1),
            reader.GetInt32(2),
            reader.GetInt32(3),
            reader.GetInt32(4),
            reader.GetInt32(5),
            reader.GetNullableDouble(6),
            reader.GetNullableDouble(7),
            reader.GetNullableDouble(8));
    }
}