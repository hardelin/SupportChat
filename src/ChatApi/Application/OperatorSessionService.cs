using ChatApi.Data;
using ChatApi.Domain;

using Npgsql;

namespace ChatApi.Application;

/// <summary>
///  Вход и выход оператора, отзыв сессий.
/// </summary>
public sealed class OperatorSessionService(
    Database database,
    OperatorRepository operators,
    PasswordHasher passwordHasher,
    TokenService tokenService,
    ILogger<OperatorSessionService> logger)
{
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(12);

    // Хеш-заглушка нужна, чтобы проверка пароля для несуществующего адреса
    // занимала столько же времени, сколько для существующего.
    private readonly string _dummyHash = passwordHasher.Hash(Guid.NewGuid().ToString("N"));

    public async Task<OperatorSessionResult> LoginAsync(
        string? emailValue,
        string? passwordValue,
        string clientIp,
        CancellationToken cancellationToken)
    {
        string email = Validation.Email(emailValue);
        string password = Validation.Password(passwordValue);

        await using NpgsqlConnection connection = await database.OpenAsync(cancellationToken);
        Operator? supportOperator = await operators.FindByEmailAsync(connection, email, cancellationToken);
        bool accountExists = supportOperator is not null && supportOperator.IsActive;
        string passwordHash = accountExists ? supportOperator!.PasswordHash : _dummyHash;
        bool passwordMatches = passwordHasher.Verify(password, passwordHash);

        if (!accountExists || !passwordMatches)
        {
            logger.LogWarning(
                "Security event: failed operator login. IP {ClientIp}.",
                clientIp);
            throw ApiException.Unauthorized("Неверный email или пароль.");
        }

        Guid sessionId = Guid.NewGuid();
        DateTimeOffset issuedAt = DateTimeOffset.UtcNow;
        DateTimeOffset expiresAt = issuedAt.Add(SessionLifetime);
        await operators.CreateSessionAsync(
            connection,
            new OperatorSession(sessionId, supportOperator!.Id, issuedAt, expiresAt, null),
            cancellationToken);
        string token = tokenService.CreateToken(
            supportOperator.Id,
            sessionId,
            supportOperator.DisplayName,
            expiresAt);
        logger.LogInformation(
            "Security event: operator {OperatorId} logged in. Session {SessionId}, IP {ClientIp}.",
            supportOperator.Id,
            sessionId,
            clientIp);
        return new OperatorSessionResult(
            sessionId,
            token,
            expiresAt,
            supportOperator.Id,
            supportOperator.DisplayName);
    }

    public async Task LogoutAsync(Actor actor, Guid sessionId, CancellationToken cancellationToken)
    {
        if (actor.Type != ActorType.Operator || actor.OperatorId is null)
        {
            throw ApiException.Forbidden();
        }

        await using NpgsqlConnection connection = await database.OpenAsync(cancellationToken);
        OperatorSession? session = await operators.FindSessionAsync(connection, sessionId, cancellationToken)
            ?? throw ApiException.NotFound("Сессия не найдена.");
        if (session.OperatorId != actor.OperatorId)
        {
            throw ApiException.Forbidden("Нельзя завершить чужую сессию.");
        }

        if (session.RevokedAt is null)
        {
            await operators.RevokeSessionAsync(connection, sessionId, actor.OperatorId.Value, cancellationToken);
            logger.LogInformation(
                "Security event: operator {OperatorId} logged out. Session {SessionId}.",
                actor.OperatorId,
                sessionId);
        }
    }
}