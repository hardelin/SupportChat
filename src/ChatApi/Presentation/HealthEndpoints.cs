using ChatApi.Data;

using Npgsql;

namespace ChatApi.Presentation;

/// <summary>
///  Проверка готовности API и подключения к PostgreSQL.
/// </summary>
public static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/health", CheckAsync);
        return endpoints;
    }

    private static async Task<IResult> CheckAsync(
        Database database,
        CancellationToken cancellationToken)
    {
        try
        {
            await using NpgsqlConnection connection = await database.OpenAsync(cancellationToken);
            await using NpgsqlCommand command = new("SELECT 1", connection);
            _ = await command.ExecuteScalarAsync(cancellationToken);
            return Results.Ok(new { status = "ok" });
        }
        catch (NpgsqlException)
        {
            return Results.Json(new { status = "degraded" }, statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }
}