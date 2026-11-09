using Npgsql;

namespace ChatApi.Data;

/// <summary>
///  Открывает соединения с PostgreSQL для Application-слоя.
/// </summary>
public sealed class Database(NpgsqlDataSource dataSource)
{
    public ValueTask<NpgsqlConnection> OpenAsync(CancellationToken cancellationToken) =>
        dataSource.OpenConnectionAsync(cancellationToken);
}