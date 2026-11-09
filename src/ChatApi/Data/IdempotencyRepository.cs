using ChatApi.Domain;

using Npgsql;

using NpgsqlTypes;

namespace ChatApi.Data;

/// <summary>
///  SQL по ключам идемпотентности.
/// </summary>
public sealed class IdempotencyRepository
{
    public async Task<IdempotencyRecord?> FindAsync(
        NpgsqlConnection connection,
        byte[] keyHash,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT key_hash, actor_id, request_hash, response_status,
                   response_body::text, created_at, expires_at
            FROM support_chat.idempotency_records
            WHERE key_hash = @key_hash
            """;
        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.Add(new NpgsqlParameter("key_hash", NpgsqlDbType.Bytea) { Value = keyHash });

        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new IdempotencyRecord(
                reader.GetFieldValue<byte[]>(0),
                reader.GetNullableGuid(1),
                reader.GetFieldValue<byte[]>(2),
                reader.GetInt16(3),
                reader.GetString(4),
                reader.GetFieldValue<DateTimeOffset>(5),
                reader.GetFieldValue<DateTimeOffset>(6))
            : null;
    }

    public async Task SaveAsync(
        NpgsqlConnection connection,
        IdempotencyRecord record,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO support_chat.idempotency_records
                (key_hash, actor_id, request_hash, response_status, response_body, created_at, expires_at)
            VALUES
                (@key_hash, @actor_id, @request_hash, @response_status, @response_body, @created_at, @expires_at)
            ON CONFLICT (key_hash) DO UPDATE
            SET actor_id = EXCLUDED.actor_id,
                request_hash = EXCLUDED.request_hash,
                response_status = EXCLUDED.response_status,
                response_body = EXCLUDED.response_body,
                created_at = EXCLUDED.created_at,
                expires_at = EXCLUDED.expires_at
            WHERE support_chat.idempotency_records.expires_at < now()
            """;
        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.Add(new NpgsqlParameter("key_hash", NpgsqlDbType.Bytea) { Value = record.KeyHash });
        command.Parameters.AddWithValue("actor_id", (object?)record.ActorId ?? DBNull.Value);
        command.Parameters.Add(new NpgsqlParameter("request_hash", NpgsqlDbType.Bytea) { Value = record.RequestHash });
        command.Parameters.AddWithValue("response_status", (short)record.ResponseStatus);
        command.Parameters.Add(new NpgsqlParameter("response_body", NpgsqlDbType.Jsonb) { Value = record.ResponseBody });
        command.Parameters.AddWithValue("created_at", record.CreatedAt);
        command.Parameters.AddWithValue("expires_at", record.ExpiresAt);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<int> DeleteExpiredAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        const string sql = "DELETE FROM support_chat.idempotency_records WHERE expires_at < now()";
        await using NpgsqlCommand command = new(sql, connection);
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }
}