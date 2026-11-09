using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using ChatApi.Data;
using ChatApi.Domain;
using ChatApi.Serialization;

using Npgsql;

namespace ChatApi.Application;

/// <summary>
///  Повтор запроса с тем же Idempotency-Key возвращает сохранённый ответ.
/// </summary>
public sealed class IdempotencyService(Database database, IdempotencyRepository repository)
{
    private const string HeaderName = "Idempotency-Key";

    public async Task<IdempotencyHandle?> PrepareAsync(
        HttpRequest request,
        string requestFingerprint,
        CancellationToken cancellationToken)
    {
        string header = request.Headers[HeaderName].ToString();
        if (string.IsNullOrWhiteSpace(header))
        {
            return null;
        }

        string key = header.Trim();
        if (!Guid.TryParse(key, out _))
        {
            throw ApiException.Validation(HeaderName, "Ожидается UUID.");
        }

        byte[] keyHash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        byte[] requestHash = SHA256.HashData(Encoding.UTF8.GetBytes(requestFingerprint));

        await using NpgsqlConnection connection = await database.OpenAsync(cancellationToken);
        IdempotencyRecord? record = await repository.FindAsync(connection, keyHash, cancellationToken);
        if (record is null || record.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            return new IdempotencyHandle(keyHash, requestHash, null);
        }

        if (!CryptographicOperations.FixedTimeEquals(record.RequestHash, requestHash))
        {
            throw ApiException.Conflict("Idempotency-Key уже использован с другим запросом.");
        }

        return new IdempotencyHandle(
            keyHash,
            requestHash,
            new CachedResponse(record.ResponseStatus, record.ResponseBody, record.ActorId));
    }

    public async Task<CachedResponse> SaveAsync(
        IdempotencyHandle handle,
        Guid? actorId,
        int statusCode,
        object body,
        CancellationToken cancellationToken)
    {
        string json = JsonSerializer.Serialize(body, ApiJson.Options);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        IdempotencyRecord record = new(
            handle.KeyHash,
            actorId,
            handle.RequestHash,
            statusCode,
            json,
            now,
            now.AddHours(24));

        await using NpgsqlConnection connection = await database.OpenAsync(cancellationToken);
        await repository.SaveAsync(connection, record, cancellationToken);
        return new CachedResponse(statusCode, json, actorId);
    }
}