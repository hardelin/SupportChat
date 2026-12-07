using ChatApi.Domain;

using Npgsql;

namespace ChatApi.Data;

/// <summary>
///  SQL по операторам, их сессиям и доступу посетителя.
/// </summary>
public sealed class OperatorRepository
{
    public async Task<Operator?> FindByEmailAsync(
        NpgsqlConnection connection,
        string email,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT id, email, password_hash, display_name, is_active, created_at
            FROM support_chat.operators
            WHERE email = @email
            """;
        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("email", email);

        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new Operator(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetBoolean(4),
                reader.GetFieldValue<DateTimeOffset>(5))
            : null;
    }

    public async Task<bool> CreateAsync(
        NpgsqlConnection connection,
        string email,
        string passwordHash,
        string displayName,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO support_chat.operators (email, password_hash, display_name)
            VALUES (@email, @password_hash, @display_name)
            ON CONFLICT (email) DO NOTHING
            """;
        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("email", email);
        command.Parameters.AddWithValue("password_hash", passwordHash);
        command.Parameters.AddWithValue("display_name", displayName);
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    public async Task<ActiveOperatorSession?> FindActiveSessionAsync(
        NpgsqlConnection connection,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT s.session_id, s.operator_id, o.display_name, s.expires_at
            FROM support_chat.operator_sessions s
            JOIN support_chat.operators o ON o.id = s.operator_id
            WHERE s.session_id = @session_id
              AND s.revoked_at IS NULL
              AND s.expires_at > now()
              AND o.is_active
            """;
        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("session_id", sessionId);

        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new ActiveOperatorSession(
                reader.GetGuid(0),
                reader.GetGuid(1),
                reader.GetString(2),
                reader.GetFieldValue<DateTimeOffset>(3))
            : null;
    }

    public async Task<OperatorSession?> FindSessionAsync(
        NpgsqlConnection connection,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT session_id, operator_id, issued_at, expires_at, revoked_at
            FROM support_chat.operator_sessions
            WHERE session_id = @session_id
            """;
        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("session_id", sessionId);

        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new OperatorSession(
                reader.GetGuid(0),
                reader.GetGuid(1),
                reader.GetFieldValue<DateTimeOffset>(2),
                reader.GetFieldValue<DateTimeOffset>(3),
                reader.GetNullableTimestamp(4))
            : null;
    }

    public async Task CreateSessionAsync(
        NpgsqlConnection connection,
        OperatorSession session,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO support_chat.operator_sessions (session_id, operator_id, issued_at, expires_at)
            VALUES (@session_id, @operator_id, @issued_at, @expires_at)
            """;
        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("session_id", session.SessionId);
        command.Parameters.AddWithValue("operator_id", session.OperatorId);
        command.Parameters.AddWithValue("issued_at", session.IssuedAt);
        command.Parameters.AddWithValue("expires_at", session.ExpiresAt);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<bool> RevokeSessionAsync(
        NpgsqlConnection connection,
        Guid sessionId,
        Guid operatorId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE support_chat.operator_sessions
            SET revoked_at = now()
            WHERE session_id = @session_id AND operator_id = @operator_id AND revoked_at IS NULL
            """;
        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("session_id", sessionId);
        command.Parameters.AddWithValue("operator_id", operatorId);
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    public async Task<Guid?> FindVisitorConversationAsync(
        NpgsqlConnection connection,
        byte[] tokenHash,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT conversation_id
            FROM support_chat.visitor_accesses
            WHERE token_hash = @token_hash
            """;
        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("token_hash", tokenHash);
        object? value = await command.ExecuteScalarAsync(cancellationToken);
        return value is null or DBNull ? null : (Guid)value;
    }

    public async Task CreateVisitorAccessAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid conversationId,
        byte[] tokenHash,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO support_chat.visitor_accesses (conversation_id, token_hash)
            VALUES (@conversation_id, @token_hash)
            """;
        await using NpgsqlCommand command = new(sql, connection, transaction);
        command.Parameters.AddWithValue("conversation_id", conversationId);
        command.Parameters.AddWithValue("token_hash", tokenHash);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<int> DeleteExpiredSessionsAsync(
        NpgsqlConnection connection,
        TimeSpan retentionAfterExpiry,
        CancellationToken cancellationToken)
    {
        const string sql = """
            DELETE FROM support_chat.operator_sessions
            WHERE expires_at < now() - @retention
            """;
        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("retention", retentionAfterExpiry);
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }
}